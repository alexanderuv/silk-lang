using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The base class of each class (rules 4.7 to 4.7.2), what a class inherits from it, and the call of
/// its constructor in the header.
/// </summary>
internal sealed partial class Binder
{
    private const string ProtectedMemberOfBaseClass = "Using a 'protected' member of a base class";

    // The classes whose headers are being bound, each because a name in the one before may mean a type that it inherits.
    private readonly List<ClassSymbol> _baseTypesInProgress = [];
    // Those of them that were asked for their base class meanwhile, which was not known yet.
    private readonly HashSet<ClassSymbol> _classesAskedInProgress = [];
    // The class of the program that each class lists as its base class, also where this makes a cycle.
    private readonly Dictionary<ClassSymbol, ClassSymbol> _listedBaseClasses = [];
    // The types that each header lists but cannot, which have been reported.
    private readonly Dictionary<DeclaredTypeSymbol, List<TypeSymbol>> _rejectedSupertypes = [];

    /// <summary>
    /// Finds the base class and the interfaces of every class and interface of the program, once every type name is
    /// declared and before any member is, and reports what is wrong with them.
    /// </summary>
    private void BindBaseTypes()
    {
        ImmutableArray<ClassSymbol> classes = [.. _typesInOrder.OfType<ClassSymbol>()];
        foreach (var type in classes)
            BaseTypeOf(type);

        // A class also depends on the one around it, whose base class can have the types that it names.
        var components = StronglyConnectedComponents<ClassSymbol>.Find(
            classes, type => new[] { _listedBaseClasses.GetValueOrDefault(type), type.DeclaringType }.OfType<ClassSymbol>());
        foreach (var (type, listed) in _listedBaseClasses)
        {
            if (type.BaseSpecifier is not { } specifier)
                throw new UnreachableException($"'{type.Name}' lists a base class.");

            // To make a final class of a cycle 'open' would not help.
            if (components[type] == components[listed])
                ReportBaseTypeCycle(type, specifier);
            else if (!listed.CanBeExtended)
                _diagnostics.Report(DiagnosticDescriptors.Binder.FinalClassExtended, specifier.Type.Span, NamedTypeOf(listed).Name);
        }

        foreach (var type in classes)
            CheckBaseClass(type);
        BindInterfaceHeaders();
    }

    private void ReportBaseTypeCycle(ClassSymbol type, DelegationSpecifier specifier)
    {
        _diagnostics.Report(DiagnosticDescriptors.Binder.BaseTypeCycle, specifier.Type.Span, type.Name);
        type.DefineBaseTypes(TypeSymbol.Error, specifier, type.Interfaces, listsUnknownTypes: true);
    }

    /// <summary>
    /// Gets the <see cref="ClassSymbol.BaseType"/> of <paramref name="type"/>, and binds its header first if
    /// that is not known yet. A header can name a type that another class inherits, so any may be needed first.
    /// </summary>
    private TypeSymbol BaseTypeOf(ClassSymbol type)
    {
        if (type.BaseType is { } known)
            return known;

        if (!_areImportsBound)
        {
            _importNeedsBaseTypes = true;
            return TypeSymbol.Error;
        }

        if (_baseTypesInProgress.IndexOf(type) is >= 0 and var first)
        {
            _classesAskedInProgress.UnionWith(_baseTypesInProgress[first..]);
            return TypeSymbol.Error;
        }

        _baseTypesInProgress.Add(type);
        var reported = _diagnostics.Count;
        BindHeader(type);
        _baseTypesInProgress.RemoveAt(_baseTypesInProgress.Count - 1);

        // A name in the header leads to a type only if the class inherits it from that type itself.
        if (_classesAskedInProgress.Remove(type)
            && type.BaseType == TypeSymbol.Error
            && _diagnostics.Count == reported
            && !_listedBaseClasses.ContainsKey(type))
        {
            ReportBaseTypeCycle(type, type.Declaration.DelegationSpecifiers[0]);
        }

        return type.BaseType ?? throw new UnreachableException($"The header of '{type.Name}' is bound.");
    }

    /// <summary>
    /// Finds the base class and the interfaces among the types that the header of <paramref name="type"/> lists, in any order.
    /// </summary>
    private void BindHeader(ClassSymbol type)
    {
        TypeSymbol? baseType = null;
        DelegationSpecifier? baseSpecifier = null;
        List<NamedTypeSymbol> interfaces = [];
        var listsUnknownTypes = false;
        foreach (var specifier in type.Declaration.DelegationSpecifiers)
        {
            if (specifier is InterfaceDelegation { ByKeyword: { } by })
            {
                ReportUnsupported(by.Span, "Delegation with 'by'");
                listsUnknownTypes = true;
            }
            else if (BindListedType(specifier.Type, type) is not { } listed)
            {
                listsUnknownTypes = true;
            }
            else if (listed.IsInterface)
            {
                listsUnknownTypes |= !TryListInterface(listed, specifier, type, interfaces);
            }
            else if (baseType is null)
            {
                (baseType, baseSpecifier) = (listed, specifier);
            }
            else
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.SeveralBaseClasses, specifier.Type.Span, type.Name, baseType.Name);
                listsUnknownTypes = true;
            }
        }

        // One that leads back to the class, or that is final, is reported once every base class is known (see BindBaseTypes).
        if (baseType is ClassSymbol listedClass)
        {
            _listedBaseClasses.Add(type, listedClass);
            if (!listedClass.CanBeExtended || listedClass.IsOrExtends(type))
                (baseType, listsUnknownTypes) = (TypeSymbol.Error, true);
        }

        type.DefineBaseTypes(
            baseType ?? (listsUnknownTypes ? TypeSymbol.Error : TypeSymbol.Any), baseSpecifier, [.. interfaces.OfType<InterfaceSymbol>()], listsUnknownTypes);
    }

    /// <summary>
    /// Binds <paramref name="syntax"/>, a type that the header of <paramref name="type"/> lists.
    /// </summary>
    /// <returns>
    /// An interface or, for a class, also a class of the program or a .NET class that can be extended, or
    /// <see langword="null"/> after reporting that it is none of them.
    /// </returns>
    private NamedTypeSymbol? BindListedType(TypeSyntax syntax, DeclaredTypeSymbol type)
    {
        var scope = _memberScopes[type];
        if (NamesOf(syntax) is not { } names)
        {
            _ = BindType(syntax, scope);
            return null;
        }

        var types = FindNamedTypes(syntax, names, scope);
        if (types.IsEmpty)
            return null;

        var named = types[^1];
        if (type is not ClassSymbol && !named.Type.IsInterface)
        {
            var (listing, listed) = TypeNames.Of(type, named.Type);
            _diagnostics.Report(DiagnosticDescriptors.Binder.ListsOnlyInterfaces, syntax.Span, listing, listed);
            AddRejectedSupertype(type, named.Type);
            return null;
        }

        if (FindReasonNotToExtend(named) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, syntax.Span, named.Name, reason);
            AddRejectedSupertype(type, named.Type);
            return null;
        }

        if (named.Definition is { } definition)
        {
            if (definition.Obstacle is { } obstacle)
            {
                ReportUnsupported(syntax.Span, DescribeType(obstacle));
                return null;
            }

            // What the class would inherit is not known.
            if (definition.LookupLevels.Missing is { } missing)
            {
                ReportMissingType(syntax.Span, missing);
                return null;
            }
        }

        // What a type itself tells a program that uses it is reported with the call of its constructor.
        ReportUsageNotices(types, names, types.Length - 1);
        return (NamedTypeSymbol)named.Type;
    }

    private void AddRejectedSupertype(DeclaredTypeSymbol type, TypeSymbol rejected)
    {
        if (!_rejectedSupertypes.TryGetValue(type, out var supertypes))
            _rejectedSupertypes.Add(type, supertypes = []);
        supertypes.Add(rejected);
    }

    /// <summary>
    /// Gets why no class of the program can extend <paramref name="type"/> (rule 4.7.1), or
    /// <see langword="null"/> if one can or if it is an interface.
    /// </summary>
    private static string? FindReasonNotToExtend(NamedType type)
    {
        const string NotAllowed = ".NET does not allow subclasses of it";
        if (type.Type == TypeSymbol.Any)
            return "every class already extends it";
        if (type.Type == TypeSymbol.Nothing)
            return NotAllowed;
        if (type.Type == TypeSymbol.Unit || type.Type is StructSymbol)
            return "it is a struct";
        if (type.Definition is not { } definition)
            return null;

        switch (definition.Kind)
        {
            case MetadataTypeKind.Interface:
                return null;
            case MetadataTypeKind.Struct:
                return "it is a struct";
            case MetadataTypeKind.Enum:
            case MetadataTypeKind.AbstractClass or MetadataTypeKind.Class
                when definition.Obstacle == MemberObstacle.Delegates
                || definition is { Namespace: "System", MetadataName: "ValueType" or "Enum" or "Array" or "Delegate" or "MulticastDelegate", DeclaringType: null }:
                return NotAllowed;
            case MetadataTypeKind.StaticClass:
                return "it is a static .NET class";
        }

        return definition.IsSealed ? "it is a sealed .NET class"
            : definition.Obstacle is not null ? null
            : definition.ConstructorsForSubclasses.IsEmpty ? "it has no accessible constructor"
            : definition.AbstractMembers.FirstOrDefault(static member => !member.IsAccessible) is { Name: var member } ? $"its abstract member '{member}' is not accessible"
            : null;
    }

    /// <summary>
    /// Checks that <paramref name="type"/> is not more visible than its base class (rules 4.5.3 and
    /// 4.7.1), and that it does not leave out .NET members that it has to implement.
    /// </summary>
    private void CheckBaseClass(ClassSymbol type)
    {
        if (type.BaseSpecifier is not { Type.Span: var span } || type.BaseType is not { } baseType || type.HasUnknownSupertypes)
            return;

        if (baseType is ClassSymbol baseClass)
            CheckExtendedTypeIsVisible(type, baseClass, span);

        if (!type.IsAbstract && type.DotNetBaseClass is { AbstractMembers.IsEmpty: false } dotNet)
            ReportUnsupported(span, $"Implementing the abstract members of '{dotNet.Name}'");
    }

    /// <summary>
    /// Checks that <paramref name="type"/> is not more visible than <paramref name="extended"/>, its base class or an
    /// interface that it extends and lists at <paramref name="span"/> (rule 4.5.3).
    /// </summary>
    private void CheckExtendedTypeIsVisible(DeclaredTypeSymbol type, DeclaredTypeSymbol extended, TextSpan span)
    {
        if (!extended.IsVisibilityKnown || !type.IsVisibilityKnown || FindLessVisible(extended, type.Visibility, type.DeclaringType) is null)
            return;

        var (name, extendedName) = TypeNames.Of(type, extended);
        _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, span, extendedName, $"it is less visible than '{name}'");
    }

    /// <summary>
    /// Gets <paramref name="type"/> and the classes that it extends, innermost first. A .NET class
    /// is the last one and stands for those that it extends itself. <c>Any</c> is not among them.
    /// </summary>
    private IEnumerable<NamedType> HierarchyOf(NamedType type)
    {
        yield return type;
        var current = type.Type as ClassSymbol;
        while (current is not null && BaseTypeOf(current) is NamedTypeSymbol baseType)
        {
            yield return NamedTypeOf(baseType);
            current = baseType as ClassSymbol;
        }
    }

    /// <summary>
    /// Gets the .NET type whose indexers and operators a value of <paramref name="type"/> has: the type
    /// itself, or the .NET class that a class of the program extends, directly or not.
    /// </summary>
    private static MetadataTypeSymbol? DotNetPartOf(TypeSymbol type) => type switch
    {
        MetadataTypeSymbol dotNet => dotNet,
        ClassSymbol { DotNetBaseClass: { } extended } => extended,
        _ => null,
    };

    /// <summary>
    /// Finds which of <paramref name="type"/>, the classes that it extends and the interfaces that it has the member
    /// <paramref name="name"/> is one of: the innermost that has one that the code in
    /// <paramref name="scope"/> can use, or one that failed.
    /// </summary>
    /// <returns>The type, or <paramref name="type"/> if none has it, whose only member of the name can then be one of <c>Any</c>.</returns>
    private NamedType FindOwner(NamedType type, string name, Scope scope)
        => HierarchyOf(type).FirstOrDefault(declaring => DeclaresMember(declaring, name, scope))
            ?? (type.Type is DeclaredTypeSymbol declared && FindInterfaceWith(declared, name, scope) is { } inherited ? NamedTypeOf(inherited) : type);

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a member <paramref name="name"/> that the code
    /// in <paramref name="scope"/> can use, or one that failed. A .NET type also has those that it inherits.
    /// </summary>
    private bool DeclaresMember(NamedType type, string name, Scope scope)
        => type.Type is DeclaredTypeSymbol declared
            ? HasFailedMember(declared, name)
                || declared.FindProperty(name) is { } property && IsVisible(property.Visibility, declared, scope)
                || declared.FindMethods(name).Any(method => !declared.IsMethodOfAny(method) && IsVisible(method, scope))
                || FindOwnNestedType(type, name, scope) is not null
            : FindMember(type, name) is var (_, member) && member is null or { IsPublic: true };

    /// <summary>
    /// Finds the member of <paramref name="type"/> that the name <paramref name="name"/> alone means in
    /// its code, its own or an inherited one (rule 4.17.7). One that failed is a variable of the error type.
    /// </summary>
    private ValueSymbol? LookUpMember(DeclaredTypeSymbol type, string name, Scope scope)
    {
        var own = _memberScopes[type].LookupLocalValueCandidates(name);
        return own.FirstOrDefault(member => member is not FunctionSymbol method || !type.IsMethodOfAny(method))
            ?? HierarchyOf(NamedTypeOf(type)).Skip(1).Select(FindValue).FirstOrDefault(static member => member is not null)
            ?? (FindInterfaceWith(type, name, scope) is { } inherited ? FindValue(NamedTypeOf(inherited)) : null)
            ?? own.FirstOrDefault();

        ValueSymbol? FindValue(NamedType declaring)
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                return _memberScopes[declared].LookupLocalValueCandidates(name).FirstOrDefault(member => member switch
                {
                    FunctionSymbol method => !declared.IsMethodOfAny(method) && IsVisible(method, scope),
                    PropertySymbol property => IsVisible(property.Visibility, declared, scope),
                    _ => true,
                });
            }

            return FindMember(declaring, name) switch
            {
                (_, null) => MethodsOf(declaring, name, isStatic: false, scope).SelectMany(static level => level).FirstOrDefault(),
                (var dotNet, { IsPublic: true, Kind: MetadataMemberKind.PropertyOrField }) => FindUsableMember(dotNet, name),
                _ => null,
            };
        }
    }

    /// <summary>
    /// Finds what <paramref name="member"/>, a .NET member that the class around <paramref name="context"/>
    /// inherits, belongs to where <paramref name="syntax"/> uses it by its name alone: <c>self</c>, or
    /// nothing if it is static. Reports why it cannot be used there.
    /// </summary>
    private ValueMemberMeaning? ResolveInheritedMember(MetadataValueMember member, IdentifierExpression syntax, BindingContext context)
    {
        if (member.Obstacle is { } obstacle)
        {
            ReportObstacle(syntax.Identifier.Span, member.DeclaringType, member.Name, obstacle);
            return null;
        }

        if (member.IsStatic)
            return new ValueMemberMeaning(member, null);

        return BindSelfExpression(syntax, context, usedByName: member) is BoundSelfExpression self ? new ValueMemberMeaning(member, self) : null;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member <paramref name="name"/> that is not known,
    /// from a type that has been reported, or one that has been reported itself. A struct does not
    /// inherit static ones (rule 4.10.3).
    /// </summary>
    private bool MayInheritUnknownMember(DeclaredTypeSymbol type, string name, bool isStatic)
        => type.HasUnknownSupertypes && (!isStatic || type is ClassSymbol)
            || HierarchyOf(NamedTypeOf(type)).Skip(1).Any(inherited => inherited.Type is DeclaredTypeSymbol declared && HasFailedMember(declared, name))
            || type.AllInterfaces.Any(inherited => HasFailedMember(inherited, name));

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/> at <paramref name="context"/> may mean a
    /// member that the type around it inherits and that is not known, or a type (see
    /// <see cref="MayInheritUnknownTypes"/>). Where there is no <c>self</c> yet, the name can mean only a static one.
    /// </summary>
    private bool MayInheritUnknownMember(string name, BindingContext context)
        => context.EnclosingType is { } type && MayInheritUnknownMember(type, name, isStatic: context.RunsBeforeObject)
            || MayInheritUnknownTypes(context.Scope);

    /// <summary>
    /// Gets whether a simple type name in <paramref name="scope"/> may mean a type that a class around it
    /// inherits and that is not known, because its base class has been reported.
    /// </summary>
    private static bool MayInheritUnknownTypes(Scope scope) => ClassesAround(scope).Any(static type => type.HasUnknownSupertypes);

    /// <summary>
    /// Reports that the innermost member <paramref name="name"/> of <paramref name="type"/> that the code in
    /// <paramref name="scope"/> can use is a <c>protected</c> one of a class that the class around the code
    /// extends (rule 4.5.6), which is not supported yet.
    /// </summary>
    /// <param name="type">The type of the value, or the type itself, that the member is used through.</param>
    /// <param name="name">The name.</param>
    /// <param name="span">Where the program names it.</param>
    /// <param name="isStatic">Whether it is used through the type itself.</param>
    /// <param name="scope">The scope of the use.</param>
    /// <param name="isCalled">
    /// Whether it is called. Then only a type is reported here, whose constructors no lookup finds. The arguments
    /// decide which method is called (see <see cref="IsProtectedInBaseClass"/>), and a property hides none (rule 4.17.5).
    /// </param>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportProtectedMember(NamedType type, string name, TextSpan span, bool isStatic, Scope scope, bool isCalled = false)
    {
        foreach (var declaring in HierarchyOf(type))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                if (DeclaresMember(declaring, name, scope))
                    return false;
                if ((!isCalled || _bodyScopes[declared].LookupLocalType(name) is not null)
                    && FindHiddenVisibility(declaring, name, scope) == Visibility.Protected.Keyword
                    && IsInSubclass(declared, type, isStatic, scope))
                {
                    return Report();
                }

                continue;
            }

            foreach (var owner in declaring.Levels.SelectMany(static level => level))
            {
                if (owner.Methods.Any(method => IsNamed(method, name)))
                    return false;
                if (owner.FindOtherMember(name) is not { } member)
                    continue;
                if (member.IsPublic)
                    return false;
                if ((!isCalled || member.Kind is MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType)
                    && member.Visibility == Visibility.Protected.Keyword
                    && IsInSubclass(owner, type, isStatic, scope))
                {
                    return Report();
                }
            }
        }

        return false;

        bool Report()
        {
            ReportUnsupported(span, ProtectedMemberOfBaseClass);
            return true;
        }
    }

    /// <summary>
    /// Finds the <c>protected</c> type <paramref name="name"/> nested in <paramref name="declaring"/> or in a .NET
    /// class that it extends, if the code in <paramref name="scope"/> can use it as a subclass (rule 4.5.6) and
    /// <paramref name="declaring"/> has no member of the name that comes before it.
    /// </summary>
    /// <returns>How many levels further out than <paramref name="declaring"/> the type is, or <see langword="null"/> if there is none.</returns>
    private int? FindProtectedNestedType(NamedType declaring, string name, Scope scope)
    {
        if (declaring.Type is DeclaredTypeSymbol declared)
        {
            return _bodyScopes[declared].LookupLocalType(name) is DeclaredTypeSymbol nested
                && nested.Visibility == Visibility.Protected
                && !IsVisible(nested, scope)
                && IsInSubclass(declared, declaring, isStatic: true, scope)
                ? 0
                : null;
        }

        foreach (var (level, owner) in declaring.Levels.Index().SelectMany(static level => level.Item.Select(owner => (level.Index, owner))))
        {
            var member = owner.FindOtherMember(name);
            if (member is { IsPublic: true } || owner.Methods.Any(method => IsNamed(method, name)))
                return null;
            if (member is { Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType }
                && member.Visibility == Visibility.Protected.Keyword
                && IsInSubclass(owner, declaring, isStatic: true, scope))
            {
                return level;
            }
        }

        return null;
    }

    /// <summary>
    /// Reports that the name <paramref name="name"/> alone means a <c>protected</c> member of a base class
    /// at <paramref name="context"/>, as the other overload does for a member after a dot.
    /// </summary>
    private bool ReportProtectedMember(string name, TextSpan span, BindingContext context)
        => context.EnclosingType is ClassSymbol type && ReportProtectedMember(NamedTypeOf(type), name, span, isStatic: false, context.Scope);

    /// <summary>
    /// Gets whether <paramref name="function"/>, which a call in <paramref name="scope"/> chose, is a
    /// <c>protected</c> method of a base class. <see cref="MethodsOf"/> has no other methods that are not visible.
    /// </summary>
    private static bool IsProtectedInBaseClass(FunctionSymbol function, Scope scope)
        => function is MetadataMethod { IsProtected: true } || !IsVisible(function, scope);

    /// <summary>
    /// Reports that an accessor that the code at <paramref name="context"/> cannot use yet is a <c>protected</c>
    /// one of a base class, which rule 4.5.6 allows it to use.
    /// </summary>
    /// <param name="visibility">The visibility of the accessor.</param>
    /// <param name="declaringType">The type that declares its property, or <see langword="null"/> at the top level.</param>
    /// <param name="receiver">The value whose property it is, or <see langword="null"/> for a static one.</param>
    /// <param name="span">Where the program names the property.</param>
    /// <param name="context">The context of the use.</param>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportProtectedAccessor(string visibility, TypeSymbol? declaringType, BoundExpression? receiver, TextSpan span, BindingContext context)
    {
        if (visibility != Visibility.Protected.Keyword
            || declaringType is null
            || !IsInSubclass(declaringType, NamedTypeOf(receiver?.Type ?? declaringType), isStatic: receiver is null, context.Scope))
        {
            return false;
        }

        ReportUnsupported(span, ProtectedMemberOfBaseClass);
        return true;
    }

    /// <summary>
    /// Gets whether a class around <paramref name="scope"/> extends <paramref name="declaring"/>, so that the
    /// code there can use its <c>protected</c> members through <paramref name="type"/> (rule 4.5.6). A value must
    /// be one of that class, as <c>super</c> is; a member that is used through a type, which <paramref name="isStatic"/> says, has none.
    /// </summary>
    private bool IsInSubclass(TypeSymbol declaring, NamedType type, bool isStatic, Scope scope)
    {
        for (var current = scope; current is not null; current = current.Parent)
        {
            if (current is TypeScope { Type: ClassSymbol around }
                && around != declaring
                && _core.IsSubtype(around, declaring)
                && (isStatic || type.IsSuper || _core.IsSubtype(type.Type, around)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Binds the call of the base constructor in the header of <paramref name="type"/>, which every
    /// constructor that does not delegate runs, or reports that there is none (rule 4.7.2).
    /// </summary>
    /// <returns>
    /// The call as the only statement of a block, or <see langword="null"/> for a class that lists no base
    /// class or after reporting an error.
    /// </returns>
    private BoundBlockStatement? BindBaseConstructorCall(ClassSymbol type)
    {
        if (type.BaseSpecifier is not { } specifier || type.BaseType is not NamedTypeSymbol baseType)
            return null;

        var name = specifier.Type.Span;
        var extended = NamedTypeOf(baseType);
        if (type.PrimaryConstructor is null)
        {
            ReportUnsupported(name, "A base class of a class that has only 'init(...)' constructors");
            return null;
        }

        if (specifier is not ConstructorDelegation call)
        {
            // An 'init(...)' that the parser abandoned may call it.
            if (type.Declaration.PrimaryConstructor is not null || !MayHaveOtherConstructors(type))
                _diagnostics.Report(DiagnosticDescriptors.Binder.BaseConstructorNotCalled, name, extended.Name);
            return null;
        }

        var list = new ArgumentList(call, name, call.OpenParen, call.Arguments, call.CloseParen);
        var scope = new FunctionScope(_memberScopes[type]);
        foreach (var parameter in type.PrimaryConstructor.Parameters)
            scope.TryDeclareValue(parameter);

        // A constructor that is 'protected' can be called here (rule 4.5.6).
        var constructors = baseType is ClassSymbol baseClass
            ? KnownConstructorsOf(baseClass).Where(constructor => constructor.Visibility == Visibility.Protected || IsVisible(constructor, scope))
            : (IEnumerable<FunctionSymbol>)(extended.Definition?.ConstructorsForSubclasses ?? []);
        var candidates = SplitCandidates([constructors]) with
        {
            MayMissConstructors = baseType is ClassSymbol declared && MayHaveOtherConstructors(declared),
        };
        if (candidates.Levels.IsEmpty && !candidates.MayMissConstructors)
        {
            if (baseType is ClassSymbol hidden)
                ReportInaccessible(name, hidden.Name, hidden.Constructors[0].Visibility);
            else
                ReportUnusableCandidates(list, candidates.Unusable);
            return null;
        }

        if (BindArguments(list, candidates, BindingContext.ForBaseCall(type, scope)) is not { Function: var constructor, Arguments: var arguments, ParameterForArgument: var parameters })
            return null;

        ReportUsageNotices(constructor, name);
        var self = new BoundSelfExpression(call, type, isMutable: false);
        return new BoundBlockStatement(null, [new BoundExpressionStatement(call, new BoundCallExpression(call, constructor, arguments, parameters, self))]);
    }
}
