using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// What names refer to: a type in a type position, by its simple or full name, and a value, a
/// type or a namespace before a dot.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds the type <paramref name="name"/> of <paramref name="namespace"/>, whatever number of
    /// type parameters it has: one that the program declares, or else a public one of the
    /// references. It is erroneous if its declaration in the program failed.
    /// </summary>
    private NamedType? FindType(string @namespace, string name)
        => FindType(@namespace, name, isGeneric: false) ?? FindType(@namespace, name, isGeneric: true);

    private NamedType? FindType(string @namespace, string name, bool isGeneric)
        => !isGeneric && @namespace == _namespace && _declaredTypes.TryGetValue(name, out var declared) ? NamedTypeOf(declared)
            : (isGeneric ? _core.References.FindGenericType(@namespace, name) : _core.References.FindType(@namespace, name)) is { } type
            ? NamedTypeOf(type)
            : null;

    /// <summary>
    /// Finds a type, or else the namespace, that the simple name <paramref name="name"/> refers to.
    /// </summary>
    private Meaning? FindTypeOrNamespace(string name, Scope scope)
        => LookUpType(name, scope)?.Types[0] ?? (HasNamespace(name) ? new NamespaceMeaning(name) : (Meaning?)null);

    /// <summary>
    /// Finds the type <paramref name="name"/> nested in <paramref name="outer"/> or in a
    /// type it derives from that is visible in <paramref name="scope"/>, unless
    /// <paramref name="outer"/> has another member of that name, which comes first. It is
    /// erroneous if its declaration in the program failed.
    /// </summary>
    private NamedType? FindNestedType(NamedType outer, string name, Scope scope)
    {
        foreach (var declaring in HierarchyOf(outer))
        {
            if (FindOwnNestedType(declaring, name, scope) is { } nested)
                return nested;
            if (DeclaresMember(declaring, name, UseSite.Of(declaring, isStatic: true, scope)))
                return null;
        }

        return null;
    }

    /// <summary>
    /// Finds the type <paramref name="name"/> that <paramref name="outer"/> itself declares, as
    /// <see cref="FindNestedType"/> does. A .NET type and an interface also have those that they inherit, where the first
    /// one stands for several of unrelated interfaces (see <see cref="ReportAmbiguousNestedType"/>).
    /// </summary>
    private NamedType? FindOwnNestedType(NamedType outer, string name, Scope scope)
        => outer.Type.IsInterface ? NestedTypesOfInterface(outer, name, scope).FirstOrDefault()
            : outer.Type is DeclaredTypeSymbol declared
            ? _bodyScopes[declared].LookupLocalType(name) is { } own && IsVisible(own, scope) ? NamedTypeOf(own) : null
            : FindMember(outer, name, UseSite.Of(outer, isStatic: true, scope)) is { IsUsable: true, Declaring: var declaring, Member.Kind: MetadataMemberKind.NestedType }
            && declaring.FindNestedType(name) is { } type
                ? NamedTypeOf(type)
                : null;

    /// <summary>
    /// Finds the innermost member <paramref name="name"/> of <paramref name="type"/> that the code at
    /// <paramref name="site"/> can use, or, if there is none, the innermost one that it cannot use, which hides nothing.
    /// One that it could use on another object comes before the others. Without a <paramref name="site"/>, only the
    /// public members can be used. An interface can have a property and a method of the name from two others. It is the
    /// property then, because a call finds the method itself (rule 4.9.1). Of a static member, or a nested type, and one that
    /// is not static, from two unrelated interfaces, it is the one that the use at <paramref name="site"/> can mean.
    /// </summary>
    private FoundMember? FindMember(NamedType type, string name, UseSite? site = null)
    {
        if (type.Definition is { } definition && NumericConversion.Find(type.Type, name) is not null)
            return new FoundMember(definition, Member: null, IsUsable: true);

        FoundMember? hidden = null;
        FoundMember? ofMethods = null;
        // The first static member or type of interfaces where the use is on a value, or the first other one where it is through the type.
        FoundMember? ofOtherKind = null;
        foreach (var declaring in type.Levels.SelectMany(static level => level))
        {
            if (HasMethodInLibrary(type.Definition, declaring, name) || site is { } use && ProtectedMethodsOf(declaring, name, use).Any())
            {
                ofMethods ??= new FoundMember(declaring, Member: null, IsUsable: true);
                if (type.Definition is not { IsInterface: true })
                    return ofMethods;
                continue;
            }

            if (declaring.FindOtherMember(name) is not { } member || ofOtherKind?.Declaring.AllInterfaces.Contains(declaring) is true)
                continue;

            var value = member.Kind == MetadataMemberKind.PropertyOrField ? declaring.FindValueMember(name) : null;
            if (value is not null
                && (IsReplacedInInterfaces(type.Definition!, value) || IsHiddenInDotNet(type.Definition!, value) || IsPassedOverStatic(type.Definition!, value, site?.Scope ?? _topLevelScope) || IsLeftOut(value)))
            {
                continue;
            }

            var found = new FoundMember(declaring, member, member.IsPublic || site is { } other && IsProtectedMemberUsable(declaring, member, other));
            if (found.IsUsable && declaring.IsInterface && site is { } place && member.IsStatic != place.IsThroughType)
            {
                ofOtherKind ??= found;
                continue;
            }

            if (found.IsUsable && (ofMethods is null || member.Kind == MetadataMemberKind.PropertyOrField))
                return found;
            if (hidden is null || site is { } here && FindClassOfReceiver(hidden.AsHidden(), here) is null && FindClassOfReceiver(found.AsHidden(), here) is not null)
                hidden = found;
        }

        if (ofOtherKind is not null && (ofMethods is null || ofOtherKind.Member?.Kind == MetadataMemberKind.PropertyOrField))
            return ofOtherKind;

        // Those of interfaces come after the members of every class (rule 4.10.3). A use through the type itself means none of
        // them, so it takes no types to find out which of them there are.
        var leftOut = site is { IsThroughType: true } ? AllLeftOutMembersOf(type, name) : LeftOutMembersOf(type, name);
        return ofMethods ?? leftOut.FirstOrDefault() switch
        {
            MetadataMethod method => new FoundMember(method.DeclaringType, Member: null, IsUsable: true),
            MetadataProperty property => new FoundMember(property.DeclaringType, property.DeclaringType.FindOtherMember(name), IsUsable: true),
            _ => hidden,
        };
    }

    /// <summary>
    /// Gets whether <paramref name="declaring"/>, which <paramref name="type"/> is or derives from, has a public method
    /// <paramref name="name"/> that <paramref name="type"/> does not only have through the interface.
    /// </summary>
    private bool HasMethodInLibrary(MetadataTypeSymbol? type, MetadataTypeSymbol declaring, string name)
        => declaring.Methods.Any(method => IsNamed(method, name) && !method.IsLeftOut && !IsOnlyInInterfaceOfLibrary(type, method));

    /// <summary>
    /// Gets the <c>protected</c> methods <paramref name="name"/> that <paramref name="declaring"/> itself declares and that
    /// the code at <paramref name="site"/> can use. Finalizers are no members in Silk (section 3.1).
    /// </summary>
    private static IEnumerable<MetadataMethod> ProtectedMethodsOf(MetadataTypeSymbol declaring, string name, UseSite site)
        => declaring.ProtectedMethods.Where(method => IsNamed(method, name)
            && method is not { Name: "Finalize", Parameters: [], IsVirtual: true }
            && IsUsableInSubclass(declaring, site.ForMember(method.IsStatic)));

    /// <summary>
    /// Gets whether <paramref name="member"/> of <paramref name="declaring"/>, one that is not a method, is a
    /// <c>protected</c> one that the code at <paramref name="site"/> can use.
    /// </summary>
    private static bool IsProtectedMemberUsable(MetadataTypeSymbol declaring, MetadataMember member, UseSite site)
    {
        if (member.Kind == MetadataMemberKind.Method || member.Visibility != Visibility.Protected.Keyword)
            return false;

        return IsUsableInSubclass(declaring, site.ForMember(member.IsStatic));
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> of <paramref name="type"/> that are visible in
    /// <paramref name="scope"/> by lookup level, innermost first (rule 4.17.6). There is one for each of the
    /// classes that a class of the program extends, also without methods, one for all the interfaces that a type of the
    /// program has (rule 4.10.3), whose order a call finds itself (see <see cref="WithoutExtended"/>), and those of
    /// <c>Any</c> are the last. The conversion members that the compiler supplies
    /// come before those of .NET. An override takes the place of the method that it overrides, at the level that first
    /// declared it, except as <see cref="IsAtLevelOfOverridden"/> says.
    /// </summary>
    /// <param name="type">The type of the value, or the type itself, that the methods are used through.</param>
    /// <param name="name">The name.</param>
    /// <param name="isStatic">
    /// Whether they are used through the type itself, or <see langword="null"/> if a static one is and any other is used
    /// through a value of exactly that type.
    /// </param>
    /// <param name="scope">The scope of the use.</param>
    private List<ImmutableArray<FunctionSymbol>> MethodsOf(NamedType type, string name, bool? isStatic, Scope scope)
    {
        var site = UseSite.Of(type, isStatic ?? false, scope);
        List<ImmutableArray<FunctionSymbol>> levels = [];
        ImmutableArray<FunctionSymbol> ofAny = [];
        var isDotNet = false;
        ImmutableArray<FunctionSymbol> leftOut = [];
        // For each overridden method, the override of it that a call names.
        Dictionary<FunctionSymbol, FunctionSymbol> overrides = [];
        foreach (var declaring in HierarchyOf(type))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                var level = ImmutableArray.CreateBuilder<FunctionSymbol>();
                foreach (var method in declared.FindMethods(name).Where(method => !declared.IsMethodOfAny(method)))
                {
                    // The code in a base class may not be able to use the override itself, only what it overrides. A call
                    // on 'super' names the method that runs.
                    var named = overrides.GetValueOrDefault(method) is { } overriding && (type.IsSuper || IsVisible(overriding, site) || !IsVisible(method, site)) ? overriding : method;
                    if (method is MethodSymbol { Overridden: { } overridden })
                        overrides.Add(overridden, named);
                    if (!IsAtLevelOfOverridden(method) && IsVisible(named, site))
                        level.Add(named);
                }

                levels.Add(level.DrainToImmutable());
                ofAny = [.. declared.FindMethods(name).Where(method => declared.IsMethodOfAny(method) && IsVisible(method, site)).Select(OverrideOf)];
                continue;
            }

            if (NumericConversion.Find(declaring.Type, name) is { } conversion)
                levels.Add([conversion]);

            // They include those of `Any`.
            levels.AddRange(declaring
                .FindMembers(owner => owner.Methods.Where(method => IsNamed(method, name) && !IsOnlyInInterfaceOfLibrary(declaring.Definition, method) && !method.IsLeftOut).Concat(ProtectedMethodsOf(owner, name, site)))
                .Select(level => level.Select(OverrideOf).ToImmutableArray()));
            ofAny = [];
            isDotNet = true;
            leftOut =
            [
                // A use through the type itself means none of them, so it takes no types to find out which of them there are.
                .. (site.IsThroughType
                    ? AllLeftOutMembersOf(declaring, name)
                    : LeftOutMembersOf(
                        declaring with { PlainSuperOf = type.PlainSuperOf },
                        name,
                        member => overrides.Keys.Any(overridden => IsLeftOut(overridden) && AreSameMember(member, overridden))))
                    .OfType<FunctionSymbol>(),
            ];
        }

        var ofInterfaces = InheritingTypeOf(type) is { } inheriting ? InterfaceMethodsOf(inheriting, name, type.IsSuper, site) : [];
        // An abstract method that a library class has for interfaces which the code cannot use can say more than the others.
        if (!site.IsThroughType)
            ofInterfaces = [.. ofInterfaces.Where(method => !leftOut.Any(other => AreSameMember(method, other) && !SaysAtLeast(method, other)))];
        ofInterfaces = [.. ofInterfaces, .. leftOut.Where(method => !ofInterfaces.Any(other => AreSameMember(method, other)))];
        if (type.Type is InterfaceSymbol extending)
            ofInterfaces = [.. ofInterfaces, .. StaticMethodsOfInterfaces(extending, name, scope)];
        // The last level of a .NET class is that of `Any`.
        if (!ofInterfaces.IsEmpty || InheritingTypeOf(type) is not null)
            levels.Insert(isDotNet ? levels.Count - 1 : levels.Count, ofInterfaces);
        levels.Add(ofAny);
        return levels;

        // The .NET classes between the one that first declares a method and the closest may override it too. The override does
        // not replace a method that the overridden one hides, but hides it as well, with its own parameter names.
        FunctionSymbol OverrideOf(FunctionSymbol method)
        {
            if (method is not MetadataMethod inherited)
                return method;

            var overriding = overrides.FirstOrDefault(pair => pair.Key is MetadataMethod overridden && overridden.DeclaringType.RunTheSame(overridden, inherited)).Value;
            if (overriding is not null && (type.IsSuper || IsVisible(overriding, site)))
                return overriding;

            return inherited.Hiders.IsEmpty ? inherited : inherited.HiddenBy([.. inherited.Hiders.Select(OverrideOf)]);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="method"/>, one of a type of the program, is looked up at the level that first declared what it
    /// overrides, and not at that of its own type (rule 4.17.6). One that implements a member of an interface counts as declared
    /// by its own type (rule 4.10.3), also if the program knows that member only as an abstract one of a library's class.
    /// </summary>
    private static bool IsAtLevelOfOverridden(FunctionSymbol method)
        => method is MethodSymbol { Overridden: { } overridden } && !IsLeftOut(overridden) || IsOverrideInInterface(method);

    /// <summary>
    /// Reports that <paramref name="name"/>, of which a type of the program has no member that can be
    /// used, is that of a member of <c>Any</c> that is not public (rule 4.5.7).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportInaccessibleMemberOfAny(string name, TextSpan span)
    {
        if (FindMember(NamedTypeOf(_core.Object), name) is not { IsUsable: false, Member: { } member })
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, member.Name, member.Visibility);
        return true;
    }

    /// <summary>
    /// Gets whether the innermost member <paramref name="name"/> of <paramref name="owner"/>, a result of
    /// <see cref="FindOwner"/>, that the code at <paramref name="site"/> can use is a method.
    /// </summary>
    private bool HasMethod(NamedType owner, string name, UseSite site)
        => owner.Type is DeclaredTypeSymbol declared
            ? declared.FindProperty(name) is null && declared.FindMethods(name).Any(method => IsVisible(method, site))
            : FindMember(owner, name, site) is { Member: null };

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member <paramref name="name"/> that the code at
    /// <paramref name="site"/> can use.
    /// </summary>
    private bool HasVisibleMember(NamedType type, string name, UseSite site)
        => HierarchyOf(type).Any(declaring => DeclaresMember(declaring, name, site))
            || InheritingTypeOf(type) is { } inheriting && FindInterfaceWith(inheriting, name, type.IsSuper, site) is not null
            || FindInterfaceWithStatic(type, name, site) is not null
            || type.Type is InterfaceSymbol && FindOwnNestedType(type, name, site.Scope) is not null
            || type.Type is DeclaredTypeSymbol declared && declared.FindMethods(name).Any(method => IsVisible(method, site));

    /// <summary>
    /// Gets whether an object of <paramref name="type"/> has a property, field or method <paramref name="name"/> that the
    /// code in <paramref name="scope"/> can use through it, and not only a static one.
    /// </summary>
    private bool HasMemberOfObject(NamedType type, string name, Scope scope)
    {
        var site = UseSite.Of(type, isStatic: false, scope);
        var owner = FindOwner(type, name, site);
        if (owner.Type is DeclaredTypeSymbol declared)
        {
            // The methods of a type of the program include the static one that it inherits from 'Any'.
            if (!declared.FindMethods(name).Any())
                return HasVisibleMember(type, name, site);
        }
        else if (FindMember(owner, name, site) is { Member: { IsStatic: false } member } found)
        {
            return found.IsUsable && member.Kind == MetadataMemberKind.PropertyOrField;
        }

        return MethodsOf(type, name, isStatic: false, scope).Exists(static level => level.Any(static method => !IsStatic(method)));
    }

    /// <summary>
    /// Gets whether a use of <paramref name="name"/>, a <see cref="HasMemberOfObject">member of an object</see> of
    /// <paramref name="type"/>, means its methods, and not a property or field that hides them.
    /// </summary>
    private bool HasMethodOfObject(NamedType type, string name, Scope scope)
    {
        var site = UseSite.Of(type, isStatic: false, scope);
        var owner = FindOwner(type, name, site);
        var hasValue = owner.Type is DeclaredTypeSymbol declared
            ? declared.FindProperty(name) is not null
            : FindMember(owner, name, site) is { Member.Kind: MetadataMemberKind.PropertyOrField };
        return !hasValue && MethodsOf(type, name, isStatic: false, scope).Exists(static level => level.Any(static method => !IsStatic(method)));
    }

    /// <summary>
    /// Gets <paramref name="type"/> as a named type. A .NET type that represents a primitive one
    /// is that one, and <c>System.Void</c> is <c>Unit</c>.
    /// </summary>
    private NamedType NamedTypeOf(TypeSymbol type) => type switch
    {
        MetadataTypeSymbol { Namespace: "System", MetadataName: "Void", DeclaringType: null } => new NamedType(TypeSymbol.Unit, null),
        MetadataTypeSymbol definition => new NamedType(definition.SilkType, definition),
        _ => new NamedType(type, _core.FindDefinition(type)),
    };

    /// <summary>
    /// Finds what is before the dot of <paramref name="syntax"/>, which is not a <c>?.</c> (see <see cref="ResolveSafeTarget"/>).
    /// A name can be that of a value, a type or a namespace (rule 6.26.3).
    /// </summary>
    /// <returns>What it refers to, or <see langword="null"/> after reporting that it refers to nothing.</returns>
    private Meaning? ResolveTarget(MemberAccessExpression syntax, BindingContext context)
    {
        switch (syntax.Target)
        {
            case IdentifierExpression identifier:
                var count = _diagnostics.Count;
                var named = ResolveIdentifier(identifier, syntax.Name, context);
                if (named is null)
                    ForgetErrorsOfUnknownMember(identifier, receiver: null, count, context);
                return named;

            case MemberAccessExpression { IsSafeNavigation: false } member:
                _nestingDepth++;
                var meaning = ResolveMember(member, syntax.Name, context);
                _nestingDepth--;
                var value = meaning is null or NamedType or NamespaceMeaning ? null : ReadMemberAfterDot(member, meaning, context);
                RecordEnd(member, meaning is null ? TypeSymbol.Error : value?.Type ?? TypeSymbol.Unit, context);
                if (value is null)
                    return meaning;

                RecordRead(member, value, context);
                return AsMeaning(value);

            case SuperExpression super:
                return AsMeaning(BindSuperExpression(super, context, isMemberUsed: true));

            default:
                return AsMeaning(BindExpression(syntax.Target, context));
        }
    }

    /// <summary>
    /// Finds what <paramref name="syntax"/>, before the dot of <paramref name="memberName"/>,
    /// refers to (rule 6.26.3). A variable, parameter or property hides a type or namespace of its name, but its own
    /// type stays available beside it, and a nested type hides a property of the top level. Between a type and a
    /// namespace, the first that has the member, and it is visible, is chosen, or, if none has it, the first there is,
    /// so that an error is about that one.
    /// </summary>
    private Meaning? ResolveIdentifier(IdentifierExpression syntax, string memberName, BindingContext context)
    {
        var name = syntax.Name;
        var value = LookUpValue(syntax, context);
        if (syntax.TypeArguments is not null)
        {
            if (!ReportTypeArguments(syntax, functions: [], LookUpType(name, context.Scope)) && BindIdentifierExpression(syntax, context).Type != TypeSymbol.Error)
            {
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.UnexpectedTypeArguments,
                    syntax.Identifier.Span,
                    name,
                    value switch
                    {
                        ParameterSymbol => "parameter",
                        ValueMemberSymbol member => member.KindName,
                        _ => "variable",
                    });
            }

            return null;
        }

        var valueType = value switch
        {
            VariableSymbol variable => variable.Type,
            ParameterSymbol parameter => parameter.Type,
            PropertySymbol property => TypeOf(property, syntax.Identifier.Span),
            MetadataValueMember { Obstacle: null } member => member.Type,
            // Its type is not known, and reading it reports why it cannot be used.
            MetadataValueMember => TypeSymbol.Error,
            BackingFieldSymbol { Property: var property } => TypeOf(property, syntax.Identifier.Span),
            _ => null,
        };
        var lookup = LookUpType(name, context.Scope);
        var isNamespace = HasNamespace(name);

        // Where the name can mean several inherited properties, it does not mean a type as well, whatever type the first one
        // has. Reading it reports the ambiguity, unless the class has been reported for it.
        var isAmbiguous = value is ValueMemberSymbol inherited && context.EnclosingType is { } user
            && (IsInConflict(user, inherited) || FindAmbiguousProperty(user, inherited, new UseSite(context.Scope, user)) is not null
                || inherited is MetadataValueMember { IsStatic: true } @static && FindAmbiguousStaticMember(user, @static, context.Scope) is not null);
        // A property whose type is not known may have that type. The code can use the type also where there is no object yet.
        var untyped = context.RunsBeforeObject && valueType == TypeSymbol.Error && value is PropertySymbol { DeclaringType: not null } own ? own : null;
        if (valueType is not null && !isAmbiguous && lookup is { IsErroneous: false, Types: [var only] } && (only.Type == valueType.DotNetType || untyped is not null))
            return new ValueOrTypeMeaning(syntax, only);

        // What is wrong with the type has been reported.
        if (untyped is not null && (lookup is { IsErroneous: true } || untyped.TypeSyntax is SimpleTypeSyntax { Name.Value: string typeName } && typeName == name))
            return null;

        var isTypeCloser = value is PropertySymbol { DeclaringType: null } && lookup is { Level.Level: < LookupLevel.Program };
        if (valueType is not null && !isTypeCloser)
        {
            if (ReadValue(syntax, context) is not { } read)
                return null;
            if (lookup?.Types.Any(type => IsUsedThroughType(type, memberName, context.Scope)) is true)
                return read with { Hidden = new(name, "type") };
            return isNamespace && NamespaceHas(name, memberName) ? read with { Hidden = new(name, "namespace") } : read;
        }

        if (lookup is { } types
            && (types.IsErroneous
                || IsTypeKeyword(memberName)
                || !isNamespace
                || !NamespaceHas(name, memberName)
                || types.Types.Any(type => HasVisibleMember(type, memberName, new UseSite(context.Scope, Receiver: null)))))
        {
            return GetOnlyType(types, syntax.Span) is { } type ? UseType(type, syntax.Span) : null;
        }

        if (isNamespace)
            return new NamespaceMeaning(name);

        return value is null && !IsInternalType(name) && _core.References.HasInternalNamespace(name)
            ? new NamespaceMeaning(name) { ReportUndefined = () => BindIdentifierExpression(syntax, context) }
            : ReadValue(syntax, context, memberName);
    }

    /// <summary>
    /// Reads the value that <paramref name="syntax"/>, before a dot, names.
    /// </summary>
    /// <param name="syntax">The name.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="memberName">The name after the dot, for what to report if there may be no value.</param>
    /// <returns>The value, or <see langword="null"/> after reporting that there is none.</returns>
    private ValueMeaning? ReadValue(IdentifierExpression syntax, BindingContext context, string? memberName = null)
    {
        var value = BindName(syntax, context, memberName);
        RecordRead(syntax, value, context);
        return AsMeaning(value);
    }

    /// <summary>
    /// Decides between the value and the type that <paramref name="meaning"/> stands for by the member
    /// <paramref name="memberName"/> after the dot. The value is read only if it is meant.
    /// </summary>
    /// <returns>The value or the type, or <see langword="null"/> after reporting that the value cannot be read.</returns>
    private Meaning? ChooseByMember(ValueOrTypeMeaning meaning, string memberName, BindingContext context)
        => IsUsedThroughType(meaning.Type, memberName, context.Scope)
            ? UseType(meaning.Type, meaning.Syntax.Span)
            : ReadValue(meaning.Syntax, context);

    /// <summary>
    /// Gets whether <paramref name="name"/> after <paramref name="type"/> and a dot means something that no value of the
    /// type has: a nested type, a static member, or <c>Type.self</c> or <c>Type.init</c>. Of a method with several
    /// overloads, one of them is enough.
    /// </summary>
    private bool IsUsedThroughType(NamedType type, string name, Scope scope)
    {
        // An instance member of an interface comes before a type nested in an unrelated one.
        var isNested = FindNestedType(type, name, scope) is not null;
        if (isNested && !type.Type.IsInterface)
            return true;

        var site = UseSite.Of(type, isStatic: false, scope);
        if (IsTypeKeyword(name))
            return !HasVisibleMember(type, name, site);

        var owner = FindOwner(type, name, site);
        if (owner.Type is DeclaredTypeSymbol declared && declared.FindProperty(name) is not null)
            return false;

        return FindMember(owner, name, site) is { Declaring: var declaring, Member.Kind: MetadataMemberKind.PropertyOrField }
            ? declaring.FindValueMember(name) is { IsStatic: true }
            : isNested || HasStaticMethod(type, name, scope) || owner.Type != type.Type && FindInterfaceWithStatic(type, name, site) is not null;
    }

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> after <paramref name="type"/> and a dot can mean a static method.
    /// </summary>
    private bool HasStaticMethod(NamedType type, string name, Scope scope)
        => MethodsOf(type, name, isStatic: null, scope).Exists(static level => level.Any(IsStatic));

    /// <summary>
    /// Reports that what <paramref name="syntax"/> names, a type or a function with type
    /// arguments, is not yet supported. A type is meant before a function, which has no type parameters,
    /// since a call that may mean a generic function reports nothing about it (<see cref="Scope.MayMeanFailedFunction"/>).
    /// </summary>
    /// <param name="syntax">The name and its type arguments.</param>
    /// <param name="functions">The functions of the name that a call may mean.</param>
    /// <param name="types">The types of the name.</param>
    /// <returns>Whether there is a type or function of the name.</returns>
    private bool ReportTypeArguments(IdentifierExpression syntax, IReadOnlyCollection<FunctionLevel> functions, TypeLookup? types)
    {
        if (types is not { } lookup)
        {
            if (functions.Count == 0)
                return false;

            ReportUnsupported(syntax.Identifier.Span, "A generic function");
        }
        else if (GetOnlyType(lookup with { Types = lookup.Types[..1] }, syntax.Identifier.Span) is not null)
        {
            ReportUnsupported(syntax.Identifier.Span, DescribeType(MemberObstacle.GenericTypes));
        }

        return true;
    }

    /// <summary>
    /// Finds what <paramref name="syntax"/> refers to: a type or namespace, by its full name, or
    /// a member of a value or type.
    /// </summary>
    /// <param name="syntax">The name after the dot and what is before it.</param>
    /// <param name="memberName">
    /// The name after the next dot, which decides between a type and a namespace of the same
    /// name, or <see langword="null"/> if there is none.
    /// </param>
    /// <param name="context">The context of the expression.</param>
    /// <returns>What it refers to, or <see langword="null"/> after reporting why it refers to nothing.</returns>
    private Meaning? ResolveMember(MemberAccessExpression syntax, string? memberName, BindingContext context)
    {
        var target = ResolveTarget(syntax, context);
        var count = _diagnostics.Count;
        var found = ResolveMemberOf(target is ValueOrTypeMeaning both ? ChooseByMember(both, syntax.Name, context) : target, syntax, memberName, context);
        if (found is null && target is NamedType or NamespaceMeaning)
            ForgetErrorsOfUnknownMember(syntax, receiver: null, count, context);
        return found;
    }

    /// <summary>
    /// Finds what <see cref="ResolveMember"/> does, where <paramref name="target"/> is what is before the dot.
    /// </summary>
    private Meaning? ResolveMemberOf(Meaning? target, MemberAccessExpression syntax, string? memberName, BindingContext context)
    {
        switch (target)
        {
            case null:
                return null;
            case NamespaceMeaning @namespace:
                return ResolveInNamespace(@namespace, syntax, memberName, context);
            case NamedType type when FindNestedType(type, syntax.Name, context.Scope) is { } nested:
                return nested.Type == TypeSymbol.Error || !CheckTypeIsNotGeneric(syntax) || ReportAmbiguousNestedType(type, nested, syntax.MemberName.Span, context.Scope) ? null
                    : memberName is null ? nested
                    : UseType(nested, syntax.MemberName.Span);
            case NamedType type:
                return ResolveMemberOfType(syntax, type, receiver: null, context);
            case ValueMeaning value:
                var used = value with { Value = WithMember(value.Value, syntax.Name, context.Scope) };
                return ResolveMemberOfValue(syntax, TypeOfMembers(used), value.Value, used.Value, context);
            default:
                throw new UnreachableException("The target of a member is a value once it has been read.");
        }
    }

    /// <summary>
    /// Finds the type or namespace that <paramref name="syntax"/> names in
    /// <paramref name="namespace"/>, or reports that there is none. The other parameters are those of
    /// <see cref="ResolveMember"/>.
    /// </summary>
    private Meaning? ResolveInNamespace(NamespaceMeaning @namespace, MemberAccessExpression syntax, string? memberName, BindingContext context)
    {
        var fullName = $"{@namespace.Name}.{syntax.Name}";
        var isNamespace = HasNamespace(fullName);
        if (FindType(@namespace.Name, syntax.Name) is { } type
            && (syntax.TypeArguments is not null || memberName is null || IsTypeKeyword(memberName) || HasVisibleMember(type, memberName, new UseSite(context.Scope, Receiver: null)) || !isNamespace || !NamespaceHas(fullName, memberName)))
        {
            // A declaration that failed has been reported.
            return type.Type == TypeSymbol.Error || !CheckTypeIsNotGeneric(syntax) ? null
                : memberName is null ? type
                : UseType(type, syntax.MemberName.Span);
        }

        if (isNamespace && syntax.TypeArguments is null)
            return new NamespaceMeaning(fullName);

        var reportUndefined = @namespace.ReportUndefined ?? (() => _diagnostics.Report(
            DiagnosticDescriptors.Binder.UndefinedTypeInNamespace, syntax.MemberName.Span, @namespace.Name, syntax.Name));
        if (_core.References.HasInternalType(@namespace.Name, syntax.Name))
            ReportInternalType(syntax.MemberName.Span, syntax.Name);
        else if (memberName is not null && syntax.TypeArguments is null && _core.References.HasInternalNamespace(fullName))
            return new NamespaceMeaning(fullName) { ReportUndefined = reportUndefined };
        else
            reportUndefined();
        return null;
    }

    /// <summary>
    /// Reports that the simple name <paramref name="name"/> means nothing in an expression, which
    /// <paramref name="undefined"/> says of a name, or that it is that of a type or, in a class or
    /// struct, of an inherited member that it cannot use (rule 4.5.7). Nothing is reported in a class
    /// or struct that may inherit a member of the name (rule 4.10.3). In the code that creates an object, a <c>this</c> is
    /// remembered in <see cref="_constructedWithUndefinedThis"/>, whatever is reported.
    /// </summary>
    /// <param name="undefined">What to report of a name that means nothing.</param>
    /// <param name="syntax">The expression that the name is.</param>
    /// <param name="span">Where the name is.</param>
    /// <param name="name">The name.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="keyword">The keyword that is meant by the name and works there, or <see langword="null"/>.</param>
    private void ReportUndefinedName(DiagnosticDescriptor undefined, Expression syntax, TextSpan span, string name, BindingContext context, string? keyword = null)
    {
        if (name is "this" && context is { IsConstruction: true, EnclosingType: { } constructed })
            _constructedWithUndefinedThis.Add(constructed);

        if (MayInheritUnknownMember(name, context))
            return;

        if (context.EnclosingType is { } type
            && (ReportExplicitMember(type, name, isSuper: false, isCall: undefined == DiagnosticDescriptors.Binder.UndefinedFunction, CanCastSelf(context) ? SelfAt(syntax, type, context) : null, span, new UseSite(context.Scope, type))
                || ReportHiddenMember(type, name, span, new UseSite(context.Scope, type))
                || ReportHiddenInheritedType(name, span, context.Scope)
                || TypesWithNestedAround(context.Scope).Prepend(type).Any(around => ReportUnusableInheritedMember(around, name, span, context.Scope))
                || ReportInaccessibleMemberOfAny(name, span)))
        {
            return;
        }

        if (IsInternalType(name))
            ReportInternalType(span, name);
        else if (keyword is not null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedNameOfKeyword, span, name, keyword);
        else
            _diagnostics.Report(undefined, span, name);
    }

    /// <summary>
    /// Gets the keyword for what <paramref name="name"/> means in C#, <c>self</c> for <c>this</c> and <c>super</c> for
    /// <c>base</c>, if it can be written instead at <paramref name="context"/>. That takes a member for <c>super</c>, and
    /// outside a class it reaches only the defaults of interfaces (rule 5.5.9).
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="memberName">The name after the dot that follows, or <see langword="null"/> if there is none.</param>
    /// <param name="context">The context of the name.</param>
    private string? FindKeywordMeantBy(string name, string? memberName, BindingContext context)
    {
        if (context is not { EnclosingType: { } type, RunsBeforeObject: false })
            return null;

        return name switch
        {
            "this" => "self",
            "base" when memberName is not null && context.DefaultOf is null && (type is ClassSymbol || HasDefault(memberName)) => "super",
            _ => null,
        };

        bool HasDefault(string member) => EffectiveMembersOf(type, member, isSuper: true, new UseSite(context.Scope, type)).Exists(static found => !IsAbstract(found));
    }

    /// <summary>
    /// Gets whether nothing has the name <paramref name="syntax"/> at <paramref name="context"/>, neither what can be used
    /// there nor what an error says more about. A member that the type around it may inherit, but that is not known, may have it.
    /// </summary>
    private bool IsUndefined(IdentifierExpression syntax, BindingContext context)
    {
        if (LookUpValue(syntax, context) is not null || context.Scope.MayMeanFailedFunction(syntax.Name))
            return false;

        // What is reported of a name without a value says why.
        var count = _diagnostics.Count;
        _ = BindIdentifierExpression(syntax, context);
        var isUndefined = _diagnostics.Count == count
            ? MayInheritUnknownMember(syntax.Name, context)
            : _diagnostics.Skip(count).Any(static diagnostic
                => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UndefinedIdentifier || diagnostic.Descriptor == DiagnosticDescriptors.Binder.UndefinedNameOfKeyword);
        _diagnostics.Truncate(count);
        return isUndefined;
    }

    /// <summary>
    /// Reports that <paramref name="name"/> is that of a .NET member that <paramref name="type"/> inherits
    /// and that is neither a value nor a method: an event or a generic type, which no program can use yet. Only an interface
    /// has the types of its interfaces (rule 4.6.6).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportUnusableInheritedMember(DeclaredTypeSymbol type, string name, TextSpan span, Scope scope)
    {
        var site = new UseSite(scope, type);
        var baseClass = (type as ClassSymbol)?.DotNetBaseClass;
        foreach (var dotNet in type.AllInterfaces.Prepend(baseClass).OfType<MetadataTypeSymbol>())
        {
            if (FindMember(NamedTypeOf(dotNet), name, site) is not { IsUsable: true, Declaring: var declaring, Member.Kind: var kind })
                continue;

            if (kind == MetadataMemberKind.Event)
                ReportObstacle(span, declaring, name, MemberObstacle.Events);
            else if (kind == MetadataMemberKind.GenericNestedType && (dotNet == baseClass || type is InterfaceSymbol))
                ReportObstacle(span, declaring, name, MemberObstacle.GenericTypes);
            else
                continue;
            return true;
        }

        return false;
    }

    private void ReportInternalType(TextSpan span, string name)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, name, "internal");

    /// <summary>
    /// Gets whether a type that is not public is all that the simple name <paramref name="name"/>,
    /// which refers to no type, could mean: one in the namespace of the file, in an imported one, or
    /// in <c>System</c>.
    /// </summary>
    private bool IsInternalType(string name)
        => _importedNamespaces.Append(_namespace).Append("System").Any(@namespace => _core.References.HasInternalType(@namespace, name));

    /// <summary>
    /// Finds the first of <paramref name="names"/>, a full name that leads to no type, that names
    /// a type that is not public in the namespace before it, and nothing that a program can name.
    /// </summary>
    /// <param name="names">The names, outermost first.</param>
    /// <returns>The index of the name, or <see langword="null"/> if there is none.</returns>
    private int? FindInternalType(string[] names)
    {
        for (var i = 0; i < names.Length; i++)
        {
            // There is nothing inside a namespace that does not exist.
            var @namespace = string.Join('.', names[..i]);
            if (i > 0 && !HasNamespace(@namespace) && !_core.References.HasInternalNamespace(@namespace))
                return null;

            if (_core.References.HasInternalType(@namespace, names[i])
                && FindType(@namespace, names[i]) is null
                && !HasNamespace(string.Join('.', names[..(i + 1)])))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    /// Checks that <paramref name="syntax"/>, which names a type, has no type arguments, or
    /// reports that they are not yet supported.
    /// </summary>
    private bool CheckTypeIsNotGeneric(MemberAccessExpression syntax)
    {
        if (syntax.TypeArguments is null)
            return true;

        ReportUnsupported(syntax.MemberName.Span, DescribeType(MemberObstacle.GenericTypes));
        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="namespace"/> has a type or namespace named <paramref name="name"/>.
    /// </summary>
    private bool NamespaceHas(string @namespace, string name)
        => FindType(@namespace, name) is not null || HasNamespace($"{@namespace}.{name}");

    private static ValueMeaning? AsMeaning(BoundExpression value) => value.Type == TypeSymbol.Error ? null : new ValueMeaning(value);

    /// <summary>
    /// Reports that <paramref name="syntax"/> names a type or a namespace where a value is needed, unless it may name a value that
    /// is not known.
    /// </summary>
    private void ReportNotAValue(Meaning meaning, Expression syntax, BindingContext context)
    {
        // The name of an import that failed has been reported there.
        if (meaning is NamedType type && type.Type == TypeSymbol.Error || StartsWithUnknownName(syntax, context))
            return;

        _diagnostics.Report(
            meaning is NamedType ? DiagnosticDescriptors.Binder.TypeUsedAsValue : DiagnosticDescriptors.Binder.NamespaceUsedAsValue,
            syntax is IdentifierExpression identifier ? identifier.Identifier.Span : syntax.Span,
            WrittenName(syntax));
    }

    /// <summary>
    /// Gets the name of a type or namespace as <paramref name="syntax"/> writes it.
    /// </summary>
    private static string WrittenName(Expression syntax) => syntax switch
    {
        IdentifierExpression identifier => identifier.Name,
        MemberAccessExpression member => $"{WrittenName(member.Target)}.{member.Name}",
        _ => throw new UnreachableException("Only names separated by dots name a type or namespace."),
    };

    /// <summary>
    /// Binds a type written as a name, or as several separated by dots.
    /// </summary>
    /// <param name="syntax">The type.</param>
    /// <param name="names">The names, outermost first.</param>
    /// <param name="scope">The scope that the type is written in.</param>
    private TypeSymbol BindTypeName(TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope)
        => UseNamedType(syntax, names, FindNamedTypes(syntax, names, scope));

    /// <summary>
    /// Gets the type that <paramref name="syntax"/> names, the last of <paramref name="types"/>, a result of
    /// <see cref="FindNamedTypes"/>. Reports why no value can have it, or what it tells a program that uses it.
    /// </summary>
    private TypeSymbol UseNamedType(TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, ImmutableArray<NamedType> types)
    {
        if (types.IsEmpty)
            return TypeSymbol.Error;

        var type = types[^1];

        // A function returning Nothing needs IL that can never fall through a call.
        if (type.Type == TypeSymbol.Nothing)
        {
            ReportUnsupported(syntax.Span, "The 'Nothing' type in a type annotation");
            return TypeSymbol.Error;
        }

        if (type.Definition?.Obstacle is { } obstacle)
        {
            ReportUnsupported(syntax.Span, DescribeType(obstacle));
            return TypeSymbol.Error;
        }

        ReportUsageNotices(types, names, types.Length);
        return type.Type;
    }

    /// <summary>
    /// Reports what the first <paramref name="count"/> of <paramref name="types"/>, a result of
    /// <see cref="FindNamedTypes"/>, tell a program that uses them. The <paramref name="names"/> start
    /// with those of the namespace, if it is written.
    /// </summary>
    private void ReportUsageNotices(ImmutableArray<NamedType> types, IReadOnlyList<SimpleTypeSyntax> names, int count)
    {
        for (var i = 0; i < count; i++)
            ReportUsageNotices(types[i].Definition?.UsageNotices ?? [], names[names.Count - types.Length + i].Span, types[i].Name);
    }

    /// <summary>
    /// Finds the types that a type written as a name, or as several separated by dots, names: the type
    /// itself, after those around it that are named before it. Reports why there is none.
    /// </summary>
    /// <param name="syntax">The type.</param>
    /// <param name="names">The names, outermost first.</param>
    /// <param name="scope">The scope that the type is written in.</param>
    /// <param name="testOperator">
    /// The <c>is</c>, <c>!is</c>, <c>as</c> or <c>as?</c> before the type, after which a name may be meant as a member of the value, or
    /// <see langword="null"/> if there is none.
    /// </param>
    /// <returns>The types, outermost first, or none after an error is reported, here or earlier.</returns>
    private ImmutableArray<NamedType> FindNamedTypes(TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope, string? testOperator = null)
    {
        string[] parts = [.. names.Select(static name => name.Name.Value as string ?? "")];

        var lookup = LookUpType(parts[0], scope);
        var (types, next) = FindTypeByName(parts, lookup, scope);

        // A declaration that failed has been reported.
        if (types is [.., { Type: var closest }] && closest == TypeSymbol.Error)
            return [];

        if (names.Any(static name => name.TypeArguments is not null))
        {
            ReportUnsupported(syntax.Span, "A generic type");
            return [];
        }

        for (var i = 1; i < types.Length; i++)
        {
            if (ReportAmbiguousNestedType(types[i - 1], types[i], names[next - types.Length + i].Span, scope, isTypeName: true))
                return [];
        }

        if (next < parts.Length)
        {
            // The first name may still mean several types, or one whose import failed.
            if (lookup is { } first && (first.IsAmbiguous || first.IsErroneous))
            {
                _ = GetOnlyType(first, names[0].Span);
                return [];
            }

            // The type may have been reported itself, or be one that is inherited from a type that has been.
            if (types is [.., { Type: DeclaredTypeSymbol outer }]
                ? MayMeanTypeInInterface(outer, parts[next])
                    || !IsOnlyTypeInHeaderOf(outer, syntax) && (outer is not StructSymbol || ListsClass(outer)) && HasUnknownSupertypes(outer)
                : types.IsEmpty && lookup is null && !HasNamespace(parts[0]) && MayInheritUnknownType(parts[0], scope))
            {
                return [];
            }

            // A type that has been reported may extend any class, so code below it may use the protected types of that one, or have
            // another one of the name.
            if (!types.IsEmpty && IsBelowBrokenHeader(scope))
                return [];

            if (testOperator is not null && types is [.., var target] && !IsWithoutValues(target) && HasMemberOfObject(target, parts[next], scope))
            {
                var type = string.Join('.', parts[..next]);
                var (cast, access) = testOperator == "as?" ? ("as?", "?.") : ("as", ".");
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.TestedTypeHasNoNestedType,
                    names[next].Span,
                    type,
                    parts[next],
                    testOperator is "as" or "as?" ? "" : $"test for '{type}' and ",
                    $"(... {cast} {TokenSpelling.InCode(type)}){access}{TokenSpelling.InCode(parts[next])}");
                return [];
            }

            var isUnknownSimpleName = types.IsEmpty && lookup is null && !HasNamespace(parts[0]);
            if (types is [.., var around]
                ? around.Type is DeclaredTypeSymbol declaring && ReportHiddenMember(declaring, parts[next], names[next].Span, new UseSite(scope, Receiver: null))
                : isUnknownSimpleName && ReportHiddenInheritedType(parts[0], names[0].Span, scope))
            {
                return [];
            }

            // The name after those of the types that were found may be there, but not be one a program can use.
            ImmutableArray<NamedType> outers =
            [
                .. (types is [.., var last] ? [last] : isUnknownSimpleName ? TypesWithNestedAround(scope).Select(NamedTypeOf) : [])
                    .SelectMany(outer => outer.Type is InterfaceSymbol extending ? extending.AllInterfaces.Select(NamedTypeOf) : [HierarchyOf(outer).Last()]),
            ];
            var member = outers
                .Select(outer => FindMember(outer, parts[next], UseSite.Of(outer, isStatic: true, scope)))
                .FirstOrDefault(static member => member is { Member.Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType });
            var isGeneric = member is { Member.Kind: MetadataMemberKind.GenericNestedType } || outers.Any(outer => FindGenericNestedType(outer, parts[next], scope) is not null);
            if (member is { IsUsable: false, Member: { } hiddenType })
                _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, names[next].Span, hiddenType.Name, hiddenType.Visibility);
            else if (isGeneric && next == parts.Length - 1)
                ReportUnsupported(syntax.Span, DescribeType(MemberObstacle.GenericTypes));
            else if ((lookup is null && !HasNamespace(parts[0]) && IsInternalType(parts[0]) ? 0 : FindInternalType(parts)) is { } hidden)
                ReportInternalType(names[hidden].Name.Span, parts[hidden]);
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedType, syntax.Span, string.Join('.', parts));
            return [];
        }

        return types;
    }

    /// <summary>
    /// Gets the classes and interfaces, which can have or inherit nested types, whose bodies are around
    /// <paramref name="scope"/>, innermost first.
    /// </summary>
    private static IEnumerable<DeclaredTypeSymbol> TypesWithNestedAround(Scope scope) => TypesAround(scope).Where(static type => type is not StructSymbol);

    /// <summary>
    /// Gets the types whose bodies are around <paramref name="scope"/>, innermost first.
    /// </summary>
    private static IEnumerable<DeclaredTypeSymbol> TypesAround(Scope scope)
    {
        for (var current = scope; current is not null; current = current.Parent)
        {
            if (current is TypeBodyScope { Type: var type })
                yield return type;
        }
    }

    /// <summary>
    /// Reports that the simple type name <paramref name="name"/>, which means no type in
    /// <paramref name="scope"/>, is that of a type that a class or interface around it inherits and cannot use (rule 4.5.7).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportHiddenInheritedType(string name, TextSpan span, Scope scope)
    {
        var inheriting = TypesWithNestedAround(scope)
            .FirstOrDefault(type => (type is InterfaceSymbol ? type.AllInterfaces.Select(NamedTypeOf) : HierarchyOf(NamedTypeOf(type)).Skip(1)).Any(IsHiddenHere));
        return inheriting is not null && ReportHiddenMember(inheriting, name, span, new UseSite(scope, Receiver: null));

        bool IsHiddenHere(NamedType declaring) => declaring.Type is DeclaredTypeSymbol declared
            ? _bodyScopes[declared].LookupLocalType(name) is DeclaredTypeSymbol
            : FindMember(declaring, name, new UseSite(scope, Receiver: null)) is { IsUsable: false, Member.Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType };
    }

    /// <summary>
    /// Finds the type that <paramref name="names"/> lead to, separated by dots: a type found by
    /// its simple name or by its full one, and then types nested in it (rules 4.3.3 and 4.3.4).
    /// </summary>
    /// <param name="names">The names, outermost first.</param>
    /// <param name="simple">What the first name refers to as a simple name, where an ambiguous one leads to no type.</param>
    /// <param name="scope">The scope that the names are written in.</param>
    /// <returns>
    /// The types that the names lead to, outermost first, and the index of the name after that of
    /// the last one, which is the one looked for if there is no other name. Otherwise they are
    /// those that the most names lead to, if any.
    /// </returns>
    private (ImmutableArray<NamedType> Types, int Next) FindTypeByName(string[] names, TypeLookup? simple, Scope scope)
    {
        (ImmutableArray<NamedType> Types, int Next) closest = ([], 0);
        for (var first = 0; first < names.Length; first++)
        {
            // There is nothing inside a namespace that does not exist.
            var @namespace = string.Join('.', names[..first]);
            if (first > 0 && !HasNamespace(@namespace))
                break;

            var outermost = first > 0 ? FindType(@namespace, names[first])
                : simple is { IsAmbiguous: false } only ? only.Types[0]
                : null;
            var types = outermost is null ? [] : ImmutableArray.Create(outermost);
            while (!types.IsEmpty && first + types.Length < names.Length && FindNestedType(types[^1], names[first + types.Length], scope) is { } nested)
                types = types.Add(nested);

            var next = first + types.Length;
            if (next == names.Length)
                return (types, next);
            if (!types.IsEmpty && next > closest.Next)
                closest = (types, next);
        }

        return closest;
    }

    /// <summary>
    /// Gets the shortest name that code in <paramref name="scope"/> can write for <paramref name="type"/>, such as <c>A</c>,
    /// <c>Outer.A</c> or the full name.
    /// </summary>
    private string NameIn(NamedTypeSymbol type, Scope scope) => FindNameIn(type, scope) ?? type.FullName;

    /// <summary>
    /// Finds the name that <see cref="NameIn"/> gives, or returns <see langword="null"/> if the code in
    /// <paramref name="scope"/> cannot use <paramref name="type"/>.
    /// </summary>
    private string? FindNameIn(NamedTypeSymbol type, Scope scope)
    {
        var names = type.FullName.Split('.');
        for (var first = names.Length - 1; first >= 0; first--)
        {
            var shorter = names[first..];
            if (FindTypeByName(shorter, LookUpType(shorter[0], scope), scope) is var (found, next) && next == shorter.Length && found is [.., { Type: var named }] && named == type)
                return string.Join('.', shorter);
        }

        return null;
    }

    /// <summary>
    /// Gets the names that <paramref name="syntax"/> consists of, outermost first, or
    /// <see langword="null"/> if it is not only names separated by dots.
    /// </summary>
    private static List<SimpleTypeSyntax>? NamesOf(TypeSyntax syntax)
    {
        List<SimpleTypeSyntax> names = [];
        while (syntax is QualifiedTypeSyntax qualified)
        {
            names.Add(qualified.Right);
            syntax = qualified.Left;
        }

        if (syntax is not SimpleTypeSyntax first)
            return null;

        names.Add(first);
        names.Reverse();
        return names;
    }

    /// <summary>
    /// Describes a type that no value can have because of <paramref name="obstacle"/>, as the
    /// subject of an error.
    /// </summary>
    private static string DescribeType(MemberObstacle obstacle)
        => obstacle == MemberObstacle.GenericTypes ? "A generic type"
            : obstacle == MemberObstacle.Delegates ? "A delegate type"
            : obstacle == MemberObstacle.RefStructs ? "A 'ref struct' type"
            : "A type that uses a feature this compiler does not know";

    /// <summary>
    /// Reports what <paramref name="type"/>, named at <paramref name="name"/>, tells a program
    /// that uses it, and returns it.
    /// </summary>
    private NamedType UseType(NamedType type, TextSpan name)
    {
        ReportUsageNotices(type.Definition?.UsageNotices ?? [], name, type.Name);
        return type;
    }

    /// <summary>
    /// Reports <paramref name="notices"/> of the type or member <paramref name="name"/>, used at
    /// <paramref name="span"/> (rule 10.4.5).
    /// </summary>
    private void ReportUsageNotices(IEnumerable<UsageNotice> notices, TextSpan span, string name)
    {
        foreach (var notice in notices)
        {
            switch (notice.Kind)
            {
                case UsageNoticeKind.Obsolete or UsageNoticeKind.ObsoleteAsError:
                    _diagnostics.Report(
                        notice.Kind == UsageNoticeKind.Obsolete ? DiagnosticDescriptors.Binder.Obsolete : DiagnosticDescriptors.Binder.ObsoleteAsError,
                        span,
                        name,
                        string.IsNullOrEmpty(notice.Text) ? "" : $": {notice.Text}");
                    break;
                case UsageNoticeKind.Experimental:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.Experimental, span, name, notice.Text ?? "");
                    break;
                default:
                    throw new UnreachableException($"Unexpected notice '{notice.Kind}'.");
            }
        }
    }

    /// <summary>
    /// What an expression before a dot, or the callee of a call, refers to.
    /// </summary>
    private abstract record Meaning;

    /// <summary>A value.</summary>
    /// <param name="Value">The bound expression, which is not erroneous.</param>
    private sealed record ValueMeaning(BoundExpression Value) : Meaning
    {
        /// <summary>
        /// Gets the type or namespace that the name of the value hides and that has the member after the dot, or
        /// <see langword="null"/> if there is none.
        /// </summary>
        public HiddenMeaning? Hidden { get; init; }
    }

    /// <summary>
    /// A name that means both a value and the type of that value, between which the member after the dot decides
    /// (see <see cref="ChooseByMember"/>).
    /// </summary>
    /// <param name="Syntax">The name.</param>
    /// <param name="Type">The type.</param>
    private sealed record ValueOrTypeMeaning(IdentifierExpression Syntax, NamedType Type) : Meaning;

    /// <summary>What a value hides because it has the same name.</summary>
    /// <param name="Name">The name.</param>
    /// <param name="Kind">What is hidden, in words: a type or a namespace.</param>
    private sealed record HiddenMeaning(string Name, string Kind);

    /// <summary>A namespace.</summary>
    /// <param name="Name">Its full name.</param>
    private sealed record NamespaceMeaning(string Name) : Meaning
    {
        /// <summary>
        /// Gets what reports the first name that means nothing, if none of the types in the
        /// namespace is public. A program cannot name such a namespace, but when the names after it
        /// lead to one of the types, the error is about that type instead.
        /// </summary>
        public Action? ReportUndefined { get; init; }
    }

    /// <summary>A property, field or constant, which is not a value before it is read.</summary>
    /// <param name="Member">The member.</param>
    /// <param name="Receiver">The value whose member it is, or <see langword="null"/> for a static one.</param>
    private sealed record ValueMemberMeaning(ValueMemberSymbol Member, BoundExpression? Receiver) : Meaning;

    /// <summary>
    /// A member of a .NET type that some code names.
    /// </summary>
    /// <param name="Declaring">The type that declares it.</param>
    /// <param name="Member">What it is, or <see langword="null"/> for a method that can be used.</param>
    /// <param name="IsUsable">Whether the code can use it, as far as its visibility is concerned.</param>
    private sealed record FoundMember(MetadataTypeSymbol Declaring, MetadataMember? Member, bool IsUsable)
    {
        /// <summary>Gets the member, which cannot be used, for an error.</summary>
        public HiddenMember AsHidden()
            => new(Declaring.SilkType, Member?.Visibility ?? throw new UnreachableException("Only a method that can be used has no description."), Member: null);
    }

    /// <summary>The methods of a name, which can only be called.</summary>
    /// <param name="Method">The first of them.</param>
    /// <param name="Receiver">The value whose methods they are, or <see langword="null"/> for static ones.</param>
    private sealed record MethodMeaning(FunctionSymbol Method, BoundExpression? Receiver) : Meaning;

    /// <summary>
    /// A type.
    /// </summary>
    /// <param name="Type">The type in Silk.</param>
    /// <param name="Definition">
    /// The .NET type that has its members, or <see langword="null"/> for a type without any,
    /// such as <c>Unit</c>, and for one that the program declares.
    /// </param>
    private sealed record NamedType(TypeSymbol Type, MetadataTypeSymbol? Definition) : Meaning
    {
        /// <summary>Gets the name the type has in Silk, whatever name the program used.</summary>
        public string Name => Type.Name;

        /// <summary>Gets the name with the namespace and the types around it.</summary>
        public string FullName => (Definition ?? Type as NamedTypeSymbol)?.FullName ?? Name;

        /// <summary>
        /// Gets whether the members of the type are used on <c>super</c>: the type is the base class of the one that the
        /// code is in.
        /// </summary>
        public bool IsSuper { get; init; }

        /// <summary>
        /// Gets the class that the code is in, if the type is the base class that a <c>super</c> without a type in angle
        /// brackets means. The member can then also be one of an interface that the class has (rule 5.5.9). It is
        /// <see langword="null"/> for any other type.
        /// </summary>
        public DeclaredTypeSymbol? PlainSuperOf { get; init; }

        /// <summary>
        /// Gets the class of the program whose members are used, if the type is one that it extends (see <see cref="HierarchyOf"/>),
        /// and otherwise <see langword="null"/>.
        /// </summary>
        public ClassSymbol? InheritedBy { get; init; }

        /// <summary>
        /// Gets what the value whose members are used hides (see <see cref="ValueMeaning.Hidden"/>), or
        /// <see langword="null"/> if it hides nothing with the member.
        /// </summary>
        public HiddenMeaning? HiddenByValue { get; init; }

        /// <summary>
        /// Gets the value whose members are used, or <see langword="null"/> if the type is not that of a value.
        /// </summary>
        public BoundExpression? Receiver { get; init; }

        /// <summary>Gets the lookup levels of the members of the type, innermost first.</summary>
        public ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Levels => Definition?.LookupLevels.Types ?? [];

        /// <inheritdoc cref="LookupLevels.FindMembers"/>
        public IEnumerable<ImmutableArray<FunctionSymbol>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
            where TMember : MetadataFunction
            => Definition?.LookupLevels.FindMembers(declaredBy).Select(ImmutableArray<FunctionSymbol>.CastUp) ?? [];
    }
}
