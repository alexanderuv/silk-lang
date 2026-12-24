using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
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
    /// Reports that <paramref name="name"/>, that of a local, a parameter or a top-level property, is the
    /// name of a type in <paramref name="scope"/> (rule 6.26.1). A type whose declaration or import failed
    /// has been reported, and what its name means is not known.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportNameOfType(Token name, Scope scope)
    {
        if (name.Value is not string text || LookUpType(text, scope) is not { IsErroneous: false })
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.ValueNamedLikeType, name.Span, text);
        return true;
    }

    /// <summary>
    /// Finds the type <paramref name="name"/> nested in <paramref name="outer"/> or in a
    /// type it derives from that is visible in <paramref name="scope"/>, unless
    /// <paramref name="outer"/> has another member of that name, which comes first. It is
    /// erroneous if its declaration in the program failed.
    /// </summary>
    private NamedType? FindNestedType(NamedType outer, string name, Scope scope)
        => outer.Type is DeclaredTypeSymbol declared
            ? _bodyScopes[declared].LookupLocalType(name) is { } own && IsVisible(own, scope) ? NamedTypeOf(own) : null
            : FindMember(outer, name) is var (declaring, member)
            && member is { Kind: MetadataMemberKind.NestedType, IsPublic: true }
            && declaring.FindNestedType(name) is { } type
                ? NamedTypeOf(type)
                : null;

    /// <summary>
    /// Finds the innermost public member <paramref name="name"/> of <paramref name="type"/> and
    /// the type that declares it, or, if there is none, the innermost one that is not public,
    /// which hides nothing. The member is <see langword="null"/> if it is a public method.
    /// </summary>
    private static (MetadataTypeSymbol Declaring, MetadataMember? Member)? FindMember(NamedType type, string name)
    {
        if (type.Definition is { } definition && NumericConversion.Find(type.Type, name) is not null)
            return (definition, null);

        (MetadataTypeSymbol Declaring, MetadataMember? Member)? inaccessible = null;
        foreach (var declaring in type.Levels.SelectMany(static level => level))
        {
            if (declaring.Methods.Any(method => IsNamed(method, name)))
                return (declaring, null);

            if (declaring.FindOtherMember(name) is not { } member)
                continue;

            if (member.IsPublic)
                return (declaring, member);
            inaccessible ??= (declaring, member);
        }

        return inaccessible;
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> of <paramref name="type"/> that are visible in
    /// <paramref name="scope"/> by lookup level, innermost first (rule 4.17.6). The conversion
    /// members that the compiler supplies come before those of .NET.
    /// </summary>
    private static List<ImmutableArray<FunctionSymbol>> MethodsOf(NamedType type, string name, Scope scope)
    {
        if (type.Type is DeclaredTypeSymbol declared)
        {
            var methods = declared.FindMethods(name).Where(method => IsVisible(method, scope)).ToLookup(declared.IsMethodOfAny);
            return [[.. methods[false]], [.. methods[true]]];
        }

        List<ImmutableArray<FunctionSymbol>> levels = [.. type.FindMembers(declaring => declaring.Methods.Where(method => IsNamed(method, name)))];
        if (NumericConversion.Find(type.Type, name) is { } conversion)
            levels.Insert(0, [conversion]);
        return levels;
    }

    /// <summary>
    /// Reports that <paramref name="name"/>, of which a type of the program has no member that can be
    /// used, is that of a member of <c>Any</c> that is not public (rule 4.5.7).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportInaccessibleMemberOfAny(string name, TextSpan span)
    {
        if (FindMember(NamedTypeOf(_core.Object), name) is not (_, { IsPublic: false } member))
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, member.Name, member.Visibility);
        return true;
    }

    /// <summary>
    /// Gets whether the innermost member <paramref name="name"/> of <paramref name="type"/> that is
    /// visible in <paramref name="scope"/> is a method.
    /// </summary>
    private static bool HasMethod(NamedType type, string name, Scope scope)
        => type.Type is DeclaredTypeSymbol declared
            ? declared.FindProperty(name) is null && declared.FindMethods(name).Any(method => IsVisible(method, scope))
            : FindMember(type, name) is (_, null);

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member <paramref name="name"/> that is visible in
    /// <paramref name="scope"/>.
    /// </summary>
    private bool HasVisibleMember(NamedType type, string name, Scope scope)
        => type.Type is DeclaredTypeSymbol declared
            ? declared.FindProperty(name) is { } property && IsVisible(property.Visibility, declared, scope)
                || declared.FindMethods(name).Any(method => IsVisible(method, scope))
                || FindNestedType(type, name, scope) is not null
            : FindMember(type, name) is var (_, member) && member is null or { IsPublic: true };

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
    /// Finds what is before the dot of <paramref name="syntax"/>. A name there can also mean a type
    /// or a namespace (rule 6.26.3), but <c>?.</c> needs a value (rule 5.5.8).
    /// </summary>
    /// <returns>What it refers to, or <see langword="null"/> after reporting that it refers to nothing.</returns>
    private Meaning? ResolveTarget(MemberAccessExpression syntax, BindingContext context)
    {
        switch (syntax.Target)
        {
            case IdentifierExpression identifier when !syntax.IsSafeNavigation:
                return ResolveIdentifier(identifier, syntax.Name, context);

            case MemberAccessExpression member when !syntax.IsSafeNavigation:
                _nestingDepth++;
                var meaning = ResolveMember(member, syntax.Name, context);
                _nestingDepth--;
                return meaning is null or NamedType or NamespaceMeaning ? meaning : AsMeaning(CheckNotNull(BindMemberRead(member, meaning, context), ExpressionUse.Value));

            default:
                return AsMeaning(BindExpression(syntax.Target, context));
        }
    }

    /// <summary>
    /// Finds what <paramref name="syntax"/>, before the dot of <paramref name="memberName"/>,
    /// refers to: a type, or else a variable, parameter or property, or a namespace (rule 6.26.3). A
    /// namespace is chosen only when what comes before it does not have the member, or it is not
    /// visible, and the namespace has it, so that any other error is about what comes first.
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
            BackingFieldSymbol { Property: var property } => TypeOf(property, syntax.Identifier.Span),
            _ => null,
        };
        var lookup = LookUpType(name, context.Scope);
        var isNamespace = HasNamespace(name);

        // Both a value and a type are found only where either has been reported, so which one is meant is not known.
        if (valueType is not null
            && (valueType == TypeSymbol.Error || lookup is null && !isNamespace || HasVisibleMember(NamedTypeOf(valueType), memberName, context.Scope)))
        {
            return AsMeaning(BindIdentifierExpression(syntax, context));
        }

        if (lookup is { } types
            && (types.IsErroneous || IsTypeKeyword(memberName) || types.Types.Any(type => HasVisibleMember(type, memberName, context.Scope))))
        {
            return UseOnlyType(types);
        }

        if (isNamespace && NamespaceHas(name, memberName))
            return new NamespaceMeaning(name);

        if (valueType is null && lookup is { } withoutMember)
            return UseOnlyType(withoutMember);

        if (valueType is null && isNamespace)
            return new NamespaceMeaning(name);

        return value is null && !IsInternalType(name) && _core.References.HasInternalNamespace(name)
            ? new NamespaceMeaning(name) { ReportUndefined = () => BindIdentifierExpression(syntax, context) }
            : AsMeaning(BindIdentifierExpression(syntax, context));

        NamedType? UseOnlyType(TypeLookup found)
        {
            if (!found.IsErroneous
                && FindPropertyHiddenByType(name, context) is { } property
                && MayHaveMember(property, memberName, context.Scope)
                && found.Types.All(type => LacksStaticMember(type, memberName, context.Scope)))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfPropertyNamedLikeType, syntax.Identifier.Span, name, memberName);
                return null;
            }

            return GetOnlyType(found, syntax.Span) is { } only ? UseType(only, syntax.Span) : null;
        }
    }

    /// <summary>
    /// Gets whether the value of <paramref name="property"/> has a member <paramref name="name"/> that is
    /// visible in <paramref name="scope"/>, or may have it because its type or the members of that type are
    /// not known. While a type is being inferred, that of the property is not, because it may depend on the first.
    /// </summary>
    private bool MayHaveMember(PropertySymbol property, string name, Scope scope)
        => !property.IsTypeKnown && _beingInferred.Count > 0
            || property.Type == TypeSymbol.Error
            || NamedTypeOf(property.Type) is var type && (HasVisibleMember(type, name, scope) || MayHaveUnknownMember(type, name));

    /// <summary>
    /// Gets whether <paramref name="type"/>, in which no member <paramref name="name"/> is found, may still
    /// have one: its declaration failed, or it is inherited from a type that is not known.
    /// </summary>
    private bool MayHaveUnknownMember(NamedType type, string name)
        => type.Type is DeclaredTypeSymbol declared
            ? HasFailedMember(declared, name) || ListsTypes(declared)
            : type.Definition is { LookupLevels.Missing: not null };

    /// <summary>
    /// Gets whether nothing in <paramref name="type"/> that is visible in <paramref name="scope"/> can be
    /// named <paramref name="name"/> after the type and a dot. It is not so where the type may have it, or
    /// where it has it but no program can use it, which has an error of its own.
    /// </summary>
    private bool LacksStaticMember(NamedType type, string name, Scope scope)
    {
        if (IsTypeKeyword(name)
            || FindNestedType(type, name, scope) is not null
            || MethodsOf(type, name, scope).Exists(static level => level.Any(IsStatic)))
        {
            return false;
        }

        if (type.Type is DeclaredTypeSymbol)
            return !MayHaveUnknownMember(type, name);

        return FindMember(type, name) switch
        {
            null => !MayHaveUnknownMember(type, name),
            (_, null or { IsPublic: false }) => true,
            var (declaring, member) => declaring.FindValueMember(member.Name) is { IsStatic: false },
        };
    }

    /// <summary>
    /// Reports that what <paramref name="syntax"/> names, a type or a function with type
    /// arguments, is not yet supported. A type is meant before a function without type parameters.
    /// </summary>
    /// <param name="syntax">The name and its type arguments.</param>
    /// <param name="functions">The functions of the name that a call may mean.</param>
    /// <param name="types">The types of the name.</param>
    /// <returns>Whether there is a type or function of the name.</returns>
    private bool ReportTypeArguments(IdentifierExpression syntax, IReadOnlyCollection<FunctionLevel> functions, TypeLookup? types)
    {
        var hasGenericFunction = functions.Any(static level => level.Functions.Any(static function => function.Declaration?.TypeParameters is not null));
        if (types is not { } lookup || hasGenericFunction)
        {
            if (functions.Count == 0)
                return false;

            ReportUnsupported(syntax.Identifier.Span, "A generic function");
        }
        else if (!lookup.IsErroneous)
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
        switch (ResolveTarget(syntax, context))
        {
            case null:
                return null;
            case NamespaceMeaning @namespace:
                return ResolveInNamespace(@namespace, syntax, memberName, context.Scope);
            case NamedType type when FindNestedType(type, syntax.Name, context.Scope) is { } nested:
                return nested.Type == TypeSymbol.Error || !CheckTypeIsNotGeneric(syntax) ? null
                    : memberName is null ? nested
                    : UseType(nested, syntax.MemberName.Span);
            case NamedType type:
                return ResolveMemberOfType(syntax, type, receiver: null, context);
            // The type of a value that `?.` is applied to is not looked into, because it says nothing yet about null.
            case ValueMeaning when syntax.IsSafeNavigation:
                BindUnsupportedExpression(syntax);
                return null;
            case ValueMeaning { Value: var value }:
                return CheckHasValue(value) ? ResolveMemberOfType(syntax, NamedTypeOf(value.Type), value, context) : null;
            default:
                throw new UnreachableException("The target of a member is a value once it has been read.");
        }
    }

    /// <summary>
    /// Finds the type or namespace that <paramref name="syntax"/> names in
    /// <paramref name="namespace"/>, or reports that there is none. The other parameters are those of
    /// <see cref="ResolveMember"/>, of whose context only the scope matters.
    /// </summary>
    private Meaning? ResolveInNamespace(NamespaceMeaning @namespace, MemberAccessExpression syntax, string? memberName, Scope scope)
    {
        var fullName = $"{@namespace.Name}.{syntax.Name}";
        var isNamespace = HasNamespace(fullName);
        if (FindType(@namespace.Name, syntax.Name) is { } type
            && (syntax.TypeArguments is not null || memberName is null || IsTypeKeyword(memberName) || HasVisibleMember(type, memberName, scope) || !isNamespace || !NamespaceHas(fullName, memberName)))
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
    /// struct, of a member of <c>Any</c> that is not public (rule 4.5.7). Nothing is reported in a class
    /// or struct that may inherit a member of the name (rule 4.10.3).
    /// </summary>
    private void ReportUndefinedName(DiagnosticDescriptor undefined, TextSpan span, string name, BindingContext context)
    {
        if (MayInheritMembers(context))
            return;

        if (context.EnclosingType is not null && ReportInaccessibleMemberOfAny(name, span))
            return;

        if (IsInternalType(name))
            ReportInternalType(span, name);
        else
            _diagnostics.Report(undefined, span, name);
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
            var @namespace = string.Join('.', names[..i]);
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

    private static Meaning? AsMeaning(BoundExpression value) => value.Type == TypeSymbol.Error ? null : new ValueMeaning(value);

    /// <summary>
    /// Reports that <paramref name="syntax"/> names a type or a namespace where a value is needed. The name
    /// alone of a type may be meant for a property that has it, <paramref name="property"/> (rule 6.26.1).
    /// </summary>
    private void ReportNotAValue(Meaning meaning, Expression syntax, PropertySymbol? property = null)
    {
        // The name of an import that failed has been reported there.
        if (meaning is NamedType type && type.Type == TypeSymbol.Error)
            return;

        _diagnostics.Report(
            meaning is NamespaceMeaning ? DiagnosticDescriptors.Binder.NamespaceUsedAsValue
                : property is null ? DiagnosticDescriptors.Binder.TypeUsedAsValue
                : DiagnosticDescriptors.Binder.PropertyNamedLikeTypeWithoutSelf,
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
    {
        string[] parts = [.. names.Select(static name => name.Name.Value as string ?? "")];

        var lookup = LookUpType(parts[0], scope);
        var (types, next) = FindTypeByName(parts, lookup, scope);

        // A declaration that failed has been reported.
        if (types is [.., { Type: var closest }] && closest == TypeSymbol.Error)
            return TypeSymbol.Error;

        if (names.Any(static name => name.TypeArguments is not null))
        {
            ReportUnsupported(syntax.Span, "A generic type");
            return TypeSymbol.Error;
        }

        if (next < parts.Length)
        {
            // The first name may still mean several types, or one whose import failed.
            if (lookup is { } first && (first.IsAmbiguous || first.IsErroneous))
            {
                _ = GetOnlyType(first, names[0].Span);
                return TypeSymbol.Error;
            }

            // The name may be that of a type which a class inherits from one that has been reported.
            if (types is [.., { Type: ClassSymbol outer }]
                ? ListsTypes(outer)
                : types.IsEmpty && lookup is null && !HasNamespace(parts[0]) && MayInheritNestedTypes(scope))
            {
                return TypeSymbol.Error;
            }

            if (types is [.., { Type: DeclaredTypeSymbol declaring }] && ReportHiddenMember(declaring, parts[next], names[next].Span, scope))
                return TypeSymbol.Error;

            // The name after those of the types that were found may be there, but not be one a program can use.
            var member = types is [.., var last] && FindMember(last, parts[next]) is var (_, found) ? found : null;
            if (member is { Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType, IsPublic: false })
                _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, names[next].Span, member.Name, member.Visibility);
            else if (member is { Kind: MetadataMemberKind.GenericNestedType } && next == parts.Length - 1)
                ReportUnsupported(syntax.Span, DescribeType(MemberObstacle.GenericTypes));
            else if ((lookup is null && !HasNamespace(parts[0]) && IsInternalType(parts[0]) ? 0 : FindInternalType(parts)) is { } hidden)
                ReportInternalType(names[hidden].Name.Span, parts[hidden]);
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedType, syntax.Span, string.Join('.', parts));
            return TypeSymbol.Error;
        }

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

        foreach (var (i, named) in types.Index())
            ReportUsageNotices(named.Definition?.UsageNotices ?? [], names[parts.Length - types.Length + i].Span, named.Name);
        return type.Type;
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
            var outermost = first > 0 ? FindType(string.Join('.', names[..first]), names[first])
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
        => obstacle == MemberObstacle.GenericTypes || obstacle == MemberObstacle.NullableValues ? "A generic type"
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
    private sealed record ValueMeaning(BoundExpression Value) : Meaning;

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

    /// <summary>The methods of a name, which can only be called.</summary>
    /// <param name="Method">The first of them.</param>
    private sealed record MethodMeaning(FunctionSymbol Method) : Meaning;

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

        /// <summary>Gets the lookup levels of the members of the type, innermost first.</summary>
        public ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Levels => Definition?.LookupLevels.Types ?? [];

        /// <inheritdoc cref="LookupLevels.FindMembers"/>
        public IEnumerable<ImmutableArray<FunctionSymbol>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
            where TMember : MetadataFunction
            => Definition?.LookupLevels.FindMembers(declaredBy).Select(ImmutableArray<FunctionSymbol>.CastUp) ?? [];
    }
}
