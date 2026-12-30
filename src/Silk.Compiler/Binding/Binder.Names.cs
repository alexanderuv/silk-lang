using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.SimilarNameNotes;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.WrittenNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// What names refer to: a type in a type position, by its simple or full name, and a value, a
/// type or a namespace before a dot.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds a type, or else the namespace, that the simple name <paramref name="name"/> refers to.
    /// </summary>
    private Meaning? FindTypeOrNamespace(string name, Scope scope)
        => _types.LookUpType(name, scope)?.Types[0] ?? (_types.HasNamespace(name) ? new NamespaceMeaning(name) : (Meaning?)null);

    /// <summary>
    /// Gets <paramref name="type"/> as a named type (see <see cref="NamedType.Of"/>).
    /// </summary>
    private NamedType NamedTypeOf(TypeSymbol type) => NamedType.Of(type, _core);

    /// <summary>
    /// Finds the name that leads to <paramref name="type"/> before a dot in the expression at <paramref name="context"/>, or returns
    /// <see langword="null"/> if none does. An array has the members of <c>System.Array</c>.
    /// </summary>
    private string? FindNameBeforeDot(NamedType type, BindingContext context)
        => FindNameIn(_types, type is { Type: ArrayTypeSymbol, Definition: { } definition } ? NamedTypeOf(definition).Type : type.Type, context.Scope, HiddenNamesAt(context));

    /// <summary>
    /// Gets which simple names mean a variable, parameter or property instead of a type before a dot in <paramref name="expression"/>, or
    /// <see langword="null"/> outside an expression, where only a type can be meant.
    /// </summary>
    private Func<string, bool>? HiddenNamesAt(BindingContext? expression)
        => expression is null ? null : name => LookUpName(name, expression) is not (MemberLookup.Missing or MemberLookup.Found { Member: FunctionSymbol });

    /// <summary>
    /// Finds what is before the dot of <paramref name="syntax"/>, which is not a <c>?.</c> (see <see cref="ResolveSafeTarget"/>).
    /// A name can be that of a value, a type or a namespace.
    /// </summary>
    /// <returns>What it refers to, or <see langword="null"/> after reporting that it refers to nothing.</returns>
    private Meaning? ResolveTarget(MemberAccessExpression syntax, BindingContext context)
    {
        switch (syntax.Target)
        {
            case IdentifierExpression identifier:
                return UseName(identifier, receiver: null, context, () => ResolveIdentifier(identifier, syntax.Name, context));

            case MemberAccessExpression { IsSafeNavigation: false } member:
                _body.Begin(member, context);
                var meaning = ResolveMember(member, syntax.Name, context);
                _body.End();
                var value = meaning is null or NamedType or NamespaceMeaning ? null : ReadMemberAfterDot(member, meaning, context);
                RecordEnd(member, meaning is null ? TypeSymbol.Error : value?.Type ?? TypeSymbol.Unit, context);
                return value is null ? meaning : AsMeaning(value);

            case SuperExpression super:
                return AsMeaning(BindSuperExpression(super, context, isMemberUsed: true));

            default:
                return AsMeaning(BindExpression(syntax.Target, context));
        }
    }

    /// <summary>
    /// Finds what <paramref name="syntax"/>, before the dot of <paramref name="memberName"/>,
    /// refers to. A variable, parameter or property hides a type or namespace of its name, but its own
    /// type stays available beside it, and a nested type hides a property of the top level. Between a type and a
    /// namespace, the first that has the member, and it is visible, is chosen, or, if none has it, the first there is,
    /// so that an error is about that one.
    /// </summary>
    private Meaning? ResolveIdentifier(IdentifierExpression syntax, string memberName, BindingContext context)
    {
        var name = syntax.Name;
        var found = LookUpValue(syntax, context);
        var value = found.First;
        if (syntax.TypeArguments is not null)
        {
            if (!ReportTypeArguments(syntax, functions: [], _types.LookUpType(name, context.Scope)) && BindIdentifierExpression(syntax, context).Type != TypeSymbol.Error)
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
            PropertySymbol property => TypeOfUsed(property, syntax.Identifier.Span, context),
            // Its type is not known, and reading it reports why it cannot be used.
            ValueMemberSymbol { Obstacle: not null } => TypeSymbol.Error,
            BackingFieldSymbol { Property: var property } => TypeOfUsed(property, syntax.Identifier.Span, context),
            ValueMemberSymbol member => member.Type,
            _ => found is MemberLookup.Unknown ? TypeSymbol.Error : null,
        };
        var lookup = _types.LookUpType(name, context.Scope);
        var isNamespace = _types.HasNamespace(name);

        // A property whose type is not known may have that type. The code can use the type also where there is no object yet.
        var untyped = context.RunsBeforeObject && valueType == TypeSymbol.Error && value is PropertySymbol { DeclaringType: not null } own ? own : null;
        // Where the name can mean several inherited properties, it does not mean a type as well, whatever type the first one
        // has. Reading it reports the ambiguity.
        if (valueType is not null && found is not MemberLookup.Ambiguous && lookup is { IsErroneous: false, Types: [var only] } && (only.Type == valueType.DotNetType || untyped is not null))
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
                || types.Types.Any(type => _members.HasVisibleMember(type, memberName, new UseSite(context.Scope, Receiver: null)))))
        {
            return _writtenTypes.GetOnlyType(_diagnostics, types, syntax.Span, context.Scope, HiddenNamesAt(context)) is { } type ? UseType(type, syntax.Span) : null;
        }

        if (isNamespace)
            return new NamespaceMeaning(name);

        return value is null && !_types.IsInternalType(name) && _core.References.HasInternalNamespace(name)
            ? new NamespaceMeaning(name) { ReportUndefined = () => BindIdentifierExpression(syntax, context) }
            : ReadValue(syntax, context);
    }

    /// <summary>
    /// Reads the value that <paramref name="syntax"/>, before a dot, names.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> after reporting that there is none.</returns>
    private ValueMeaning? ReadValue(IdentifierExpression syntax, BindingContext context)
    {
        var value = BindName(syntax, context);
        RecordUnknown(syntax, value.Type, context);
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
            : ReadValue(meaning.Syntax, context) is { } read ? read with { OfSameName = meaning.Type } : null;

    /// <summary>
    /// Gets whether <paramref name="name"/> after <paramref name="type"/> and a dot means something that no value of the
    /// type has: a nested type, a static member, or <c>Type.self</c> or <c>Type.init</c>. Of a method with several
    /// overloads, one of them is enough.
    /// </summary>
    private bool IsUsedThroughType(NamedType type, string name, Scope scope)
    {
        // An instance member of an interface comes before a type nested in an unrelated one.
        var isNested = _types.FindNestedType(type, name, scope) is not null;
        if (isNested && !type.Type.IsInterface)
            return true;

        var site = UseSite.Of(type, isStatic: false, scope);
        if (IsTypeKeyword(name))
            return !_members.HasVisibleMember(type, name, site);

        var owner = _members.FindOwner(type, name, site);
        if (owner.Type is DeclaredTypeSymbol declared && declared.FindProperty(name) is not null)
            return false;

        return _members.FindMember(owner, name, site) is { Declaring: var declaring, Member.Kind: MetadataMemberKind.PropertyOrField }
            ? declaring.FindValueMember(name) is { IsStatic: true }
            : isNested || _members.HasStaticMethod(type, name, scope) || owner.Type != type.Type && _members.FindInterfaceWithStatic(type, name, site) is not null;
    }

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
        else if (_writtenTypes.GetOnlyType(_diagnostics, lookup with { Types = lookup.Types[..1] }, syntax.Identifier.Span, _topLevelScope) is not null)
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
        if (target is ValueOrTypeMeaning both)
            target = ChooseByMember(both, syntax.Name, context);
        return target is NamedType or NamespaceMeaning
            ? UseName(syntax, receiver: null, context, () => ResolveMemberOf(target, syntax, memberName, context))
            : ResolveMemberOf(target, syntax, memberName, context);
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
            case NamedType type when _types.FindNestedType(type, syntax.Name, context.Scope) is { } nested:
                return nested.Type == TypeSymbol.Error || !CheckTypeIsNotGeneric(syntax) || _writtenTypes.ReportAmbiguousNestedType(_diagnostics, type, nested, syntax.MemberName.Span, context.Scope, HiddenNamesAt(context)) ? null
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
        var isNamespace = _types.HasNamespace(fullName);
        if (_types.FindType(@namespace.Name, syntax.Name) is { } type
            && (syntax.TypeArguments is not null || memberName is null || IsTypeKeyword(memberName) || _members.HasVisibleMember(type, memberName, new UseSite(context.Scope, Receiver: null)) || !isNamespace || !NamespaceHas(fullName, memberName)))
        {
            // A declaration that failed has been reported.
            return type.Type == TypeSymbol.Error || !CheckTypeIsNotGeneric(syntax) ? null
                : memberName is null ? type
                : UseType(type, syntax.MemberName.Span);
        }

        if (isNamespace && syntax.TypeArguments is null)
            return new NamespaceMeaning(fullName);

        var reportUndefined = @namespace.ReportUndefined ?? (() => _diagnostics.Report(
            DiagnosticDescriptors.Binder.UndefinedTypeInNamespace,
            syntax.MemberName.Span,
            _writtenTypes.NotesOnSimilarIn(_diagnostics, @namespace.Name, syntax.MemberName.Span, syntax.Name),
            @namespace.Name,
            syntax.Name));
        if (_core.References.HasInternalType(@namespace.Name, syntax.Name))
            _diagnostics.Add(InternalTypeError(syntax.MemberName.Span, syntax.Name));
        else if (memberName is not null && syntax.TypeArguments is null && _core.References.HasInternalNamespace(fullName))
            return new NamespaceMeaning(fullName) { ReportUndefined = reportUndefined };
        else
            reportUndefined();
        return null;
    }

    /// <summary>Finds what a simple name means as a value or a method, or reports why it means neither.</summary>
    private Meaning? ResolveName(IdentifierExpression syntax, BindingContext context)
    {
        var lookup = LookUpValue(syntax, context);
        var found = lookup.First;
        if (found is PropertySymbol used)
            _ = TypeOfUsed(used, syntax.Identifier.Span, context);
        switch (found)
        {
            case VariableSymbol or ParameterSymbol:
                return new LocalMeaning(found);
            case BackingFieldSymbol field:
                return new ValueMemberMeaning(field, OwnerOfField(field.Property, syntax, context));
            case PropertySymbol { DeclaringType: null } property:
                return CheckIsInitialized(property, syntax, context) ? new ValueMemberMeaning(property, Receiver: null) : null;
            case ValueMemberSymbol member:
                return ResolveMemberOfSelf(member, lookup, syntax, context);
            case FunctionSymbol function:
                return new MethodMeaning(function, Receiver: null);
        }

        if (lookup is MemberLookup.Unknown || ReportNameOfNoMember(syntax.Name, syntax.Identifier.Span, context))
            return null;

        if (FindTypeOrNamespace(syntax.Name, context.Scope) is { } meaning)
            ReportNotAValue(meaning, syntax, context);
        else
            ReportUndefinedName(DiagnosticDescriptors.Binder.UndefinedIdentifier, syntax, syntax.Identifier.Span, syntax.Name, context);
        return null;
    }

    /// <summary>
    /// Reports that <paramref name="name"/>, which means no value or only a top-level function, is a parameter of the primary constructor
    /// or a member of a class around the type. The name alone means neither.
    /// </summary>
    /// <returns>Whether it is one, also if nothing is reported because the member is not known.</returns>
    private bool ReportNameOfNoMember(string name, TextSpan span, BindingContext context)
    {
        if (context.EnclosingType is not { } type)
            return false;

        if (type.PrimaryConstructor?.Parameters.FirstOrDefault(parameter => parameter.Name == name) is { } parameter)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorParameterUsedInMember, span, name, AdviceForParameter(parameter, type, context));
            return true;
        }

        if (_members.FindTypeAroundWith(type, name, context.Scope) is not var (outer, hasFailed))
            return false;

        if (!hasFailed)
            _diagnostics.Add(WrongKindError(name, span, NamedTypeOf(outer), isStatic: _members.HasMemberOfObject(NamedTypeOf(outer), name, context.Scope), context));
        return true;
    }

    /// <summary>
    /// Gets what a message says about the use at <paramref name="context"/> of <paramref name="parameter"/>, one of the primary
    /// constructor of <paramref name="type"/> that is no property: how to declare one, unless a property has no value there either.
    /// </summary>
    private string AdviceForParameter(ParameterSymbol parameter, DeclaredTypeSymbol type, BindingContext context)
    {
        // A property is no variable that '&' could pass either.
        if (context.RunsBeforeObject || context.Use is { Kind: UseKind.Reference, Syntax: var passed } && WithoutParentheses(passed) is IdentifierExpression)
            return "parameter of the primary constructor, which has no value here";

        // A property cannot have the name of its type or of a nested one.
        var rename = parameter.Name == type.Name || _types.FindNestedType(NamedTypeOf(type), parameter.Name, context.Scope) is not null ? "give it another name and " : "";
        return $"constructor parameter; {rename}declare it with {(IsChanged(parameter, context.Use) ? "'var'" : "'let' or 'var'")} to use it in members";
    }

    /// <summary>
    /// Gets whether <paramref name="use"/>, an assignment or a call, if it begins with the name of <paramref name="parameter"/>,
    /// needs it to be a <c>var</c>: it assigns the parameter, or changes a struct in it.
    /// </summary>
    private bool IsChanged(ParameterSymbol parameter, EnclosingUse? use)
    {
        if (use is not { Kind: var kind, Part: var used })
            return false;

        Stack<string> members = [];
        var element = kind == UseKind.Call ? null : WithoutParentheses(used) as IndexExpression;
        var first = WithoutParentheses(element?.Target ?? used);
        for (; first is MemberAccessExpression { Name: var name, Target: var target }; first = WithoutParentheses(target))
            members.Push(name);
        if (first is not IdentifierExpression identifier || identifier.Name != parameter.Name)
            return false;
        if (members.Count == 0 && element is null)
            return kind != UseKind.Call;

        // An object that a 'let' refers to can change.
        var type = parameter.Type;
        while (type.IsValueType)
        {
            // What is left is the element of a struct.
            if (!members.TryPop(out var member))
                return true;
            if (members.Count == 0 && element is null)
                return kind != UseKind.Call || type is StructSymbol called && called.Methods.Any(method => method.Name == member && method.IsMutating);

            type = type switch
            {
                StructSymbol @struct when @struct.FindProperty(member) is { } property => property.Type,
                MetadataTypeSymbol dotNet when dotNet.FindValueMember(member) is { } value => value.Type,
                _ => TypeSymbol.Error,
            };
        }

        return false;
    }

    /// <summary>
    /// Reports that a simple name means nothing in an expression, or why what it means cannot be used. Nothing is reported if
    /// the type may inherit a member with that name.
    /// </summary>
    private void ReportUndefinedName(DiagnosticDescriptor undefined, Expression syntax, TextSpan span, string name, BindingContext context)
    {
        if (_unknownMembers.MayInherit(name, context))
            return;

        if (context.EnclosingType is { } type
            && _members.LookUpUnusableName(type, name, isCall: undefined == DiagnosticDescriptors.Binder.UndefinedFunction, context.Scope) is { } lookup)
        {
            _ = Report(lookup, new MemberUse(NamedTypeOf(type) with { Receiver = SelfAt(syntax, type, context) }, name, span, IsStatic: false, context));
            return;
        }

        if (_types.IsInternalType(name))
            _diagnostics.Add(InternalTypeError(span, name));
        else
            _diagnostics.Report(undefined, span, NotesOnSimilarName(name, span, context), name);
    }

    private ImmutableArray<DiagnosticNote> NotesOnSimilarName(string written, TextSpan span, BindingContext context)
        => NotesOnSimilar(
            _diagnostics,
            span,
            written,
            context.Scope.NamesOfValues.Concat(context.EnclosingType is { } type ? _members.NamesOf(NamedTypeOf(type)) : []).Concat(_writtenTypes.NamesOfTypesIn(context.Scope)),
            name => LookUpName(name, context) is not MemberLookup.Missing || _unknownMembers.MayInherit(name, context) || FindTypeOrNamespace(name, context.Scope) is not null);

    /// <summary>
    /// Gets whether nothing has the name <paramref name="syntax"/> at <paramref name="context"/>, neither what can be used
    /// there nor what an error says more about. A member that the type around it may inherit, but that is not known, may have it.
    /// </summary>
    private bool IsUndefined(IdentifierExpression syntax, BindingContext context)
    {
        if (LookUpValue(syntax, context) is not MemberLookup.Missing || context.Scope.MayMeanFailedFunction(syntax.Name))
            return false;

        // What is reported of a name without a value says why.
        var reasons = _body.Try(() => BindIdentifierExpression(syntax, context)).Diagnostics;
        return reasons.Count == 0
            ? _unknownMembers.MayInherit(syntax.Name, context)
            : reasons.Any(static diagnostic => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UndefinedIdentifier);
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
        => _types.FindType(@namespace, name) is not null || _types.HasNamespace($"{@namespace}.{name}");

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
    /// Reports what <paramref name="type"/>, named at <paramref name="name"/>, tells a program
    /// that uses it, and returns it.
    /// </summary>
    private NamedType UseType(NamedType type, TextSpan name)
    {
        ReportUsageNotices(type.Definition?.UsageNotices ?? [], name, type.Name);
        return type;
    }

    private void ReportUsageNotices(IEnumerable<UsageNotice> notices, TextSpan span, string name)
    {
        foreach (var notice in notices)
            _diagnostics.Add(notice.DiagnosticAt(span, name));
    }

    private TypeSymbol BindType(TypeSyntax? syntax, Scope scope) => _writtenTypes.Bind(_diagnostics, syntax, scope);
}
