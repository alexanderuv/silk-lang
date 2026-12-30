using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.SimilarNameNotes;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>
/// Finds the types that a program writes, and says why there is none. Each error goes to the bag that the caller passes.
/// </summary>
internal sealed class WrittenTypes(ProgramTypes programTypes, MembersOfTypes members, UnknownUses unknownUses, CoreTypes core)
{
    /// <summary>Gets the type, or <see cref="TypeSymbol.Error"/> once an error is reported, here or by the parser.</summary>
    public TypeSymbol Bind(DiagnosticBag diagnostics, TypeSyntax? typeSyntax, Scope scope)
    {
        switch (typeSyntax)
        {
            case null:
                return TypeSymbol.Error;

            case not null when typeSyntax.FindNames() is { } names:
                return BindTypeName(diagnostics, typeSyntax, names, scope);

            case NullableTypeSyntax nullable:
                return BindNullableType(diagnostics, nullable, scope);

            case ParenthesizedTypeSyntax:
                return Bind(diagnostics, typeSyntax.WithoutParentheses(), scope);

            default:
                diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, typeSyntax.Span, typeSyntax.DescriptionAtStart);
                return TypeSymbol.Error;
        }
    }

    /// <summary>Binds a return type, the only place for <c>Nothing</c>. Without one it is <c>Unit</c>.</summary>
    public TypeSymbol BindReturnType(DiagnosticBag diagnostics, TypeSyntax? typeSyntax, Scope scope)
    {
        if (typeSyntax is null)
            return TypeSymbol.Unit;

        var syntax = typeSyntax.WithoutParentheses();
        if (syntax.FindNames() is not { } names)
            return Bind(diagnostics, syntax, scope);

        var types = FindNamedTypes(diagnostics, syntax, names, scope);
        return types is [.., { Type: var type }] && type == TypeSymbol.Nothing ? type : UseNamedType(diagnostics, syntax, names, types);
    }

    /// <summary>Binds the type of a parameter or variable. It cannot be <c>Unit</c>, which is <c>void</c> in .NET.</summary>
    public TypeSymbol BindParameterOrVariableType(DiagnosticBag diagnostics, TypeSyntax? typeSyntax, string name, Scope scope, DiagnosticDescriptor unitDescriptor)
    {
        var type = Bind(diagnostics, typeSyntax, scope);
        // A missing annotation binds to Error, never Unit.
        if (typeSyntax is null || type != TypeSymbol.Unit)
            return type;

        diagnostics.Report(unitDescriptor, typeSyntax.Span, name);
        return TypeSymbol.Error;
    }

    /// <summary>Binds the type after <c>is</c>, <c>!is</c>, <c>as</c> or <c>as?</c>. It must have values.</summary>
    public TypeSymbol BindTestedType(DiagnosticBag diagnostics, TypeSyntax syntax, string @operator, Scope scope)
        => BindTestedType(diagnostics, syntax, @operator, scope, nullable: null);

    // The nullable type is the one around the tested type, if there is any.
    private TypeSymbol BindTestedType(DiagnosticBag diagnostics, TypeSyntax syntax, string @operator, Scope scope, NullableTypeSyntax? nullable)
    {
        syntax = syntax.WithoutParentheses();
        if (syntax is NullableTypeSyntax inner)
            return MadeNullable(BindTestedType(diagnostics, inner.ElementType, @operator, scope, inner));

        if (syntax.FindNames() is not { } names)
            return Bind(diagnostics, syntax, scope);

        var types = FindNamedTypes(diagnostics, syntax, names, scope, @operator);
        if (types is [.., var type] && type.IsWithoutValues)
        {
            // 'Unit' and 'Nothing' cannot be nullable anywhere.
            if (nullable is not null && (type.Type == TypeSymbol.Unit || type.Type == TypeSymbol.Nothing))
                diagnostics.Report(DiagnosticDescriptors.Binder.TypeCannotBeNullable, nullable.Span, type.Type.Name);
            else
                diagnostics.Report(DiagnosticDescriptors.Binder.TestedTypeHasNoValues, syntax.Span, type.Name, @operator);
            return TypeSymbol.Error;
        }

        return UseNamedType(diagnostics, syntax, names, types);
    }

    /// <summary>Gets the <c>T</c> of <c>T?</c>, the last of <paramref name="types"/>, or reports why it cannot be nullable.</summary>
    public TypeSymbol UseElementType(DiagnosticBag diagnostics, NullableTypeSyntax syntax, ImmutableArray<NamedType> types)
    {
        var element = syntax.ElementType.WithoutParentheses();
        if (types is not [.., { Type: var named }] || named != TypeSymbol.Unit && named != TypeSymbol.Nothing)
            return UseNamedType(diagnostics, element, element.FindNames()!, types);

        diagnostics.Report(DiagnosticDescriptors.Binder.TypeCannotBeNullable, syntax.Span, named.Name);
        return TypeSymbol.Error;
    }

    /// <summary>Reports why <paramref name="lookup"/> found no type, unless that is unknown.</summary>
    public void ReportNotFound(DiagnosticBag diagnostics, TypeNameLookup lookup, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope)
        => ReportNotFound(diagnostics, lookup, syntax, names, scope, testOperator: null);

    private void ReportNotFound(
        DiagnosticBag diagnostics, TypeNameLookup lookup, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope, string? testOperator)
    {
        switch (lookup)
        {
            case TypeNameLookup.Unknown:
                break;
            case TypeNameLookup.Generic:
                diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, syntax.Span, "A generic type");
                break;
            case TypeNameLookup.Ambiguous ambiguous:
                _ = GetOnlyType(diagnostics, ambiguous.First, names[0].Span, scope);
                break;
            case TypeNameLookup.AmbiguousNested ambiguous:
                ReportAmbiguousNestedType(diagnostics, ambiguous.Nested, ambiguous.Other, names[ambiguous.Index].Span, scope);
                break;
            case TypeNameLookup.Missing missing:
                ReportMissingName(diagnostics, missing, syntax, names, scope, testOperator);
                break;
            default:
                throw new UnreachableException($"Unexpected result '{lookup}'.");
        }
    }

    /// <summary>Reports the usage notices of the first <paramref name="count"/> types. The names may start with those of a namespace.</summary>
    public static void ReportUsageNotices(DiagnosticBag diagnostics, ImmutableArray<NamedType> types, IReadOnlyList<SimpleTypeSyntax> names, int count)
    {
        for (var i = 0; i < count; i++)
        {
            foreach (var notice in types[i].Definition?.UsageNotices ?? [])
                diagnostics.Add(notice.DiagnosticAt(names[names.Count - types.Length + i].Span, types[i].Name));
        }
    }

    /// <summary>
    /// Gets the one type that was found, or reports that the name is ambiguous. <paramref name="isHidden"/> gets which names mean a value
    /// there, and is <see langword="null"/> where only a type can be meant.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> if the name is ambiguous, or if it is that of an import that failed, which is reported elsewhere.
    /// </returns>
    public NamedType? GetOnlyType(DiagnosticBag diagnostics, TypeLookup lookup, TextSpan span, Scope scope, Func<string, bool>? isHidden = null)
    {
        if (lookup.IsAmbiguous)
        {
            var canWriteFullName = lookup.Types[..2].All(type => LeadsTo(programTypes, type.FullName.Split('.'), type.Type, scope, isHidden));
            diagnostics.Report(
                DiagnosticDescriptors.Binder.AmbiguousTypeName,
                span,
                lookup.Name,
                TokenSpelling.InCode(lookup.Types[0].FullName),
                TokenSpelling.InCode(lookup.Types[1].FullName),
                canWriteFullName ? "; write the full name" : "");
            return null;
        }

        return lookup.IsErroneous ? null : lookup.Types[0];
    }

    /// <summary>
    /// Reports a nested type whose name can mean another one as well, and returns whether it does. <paramref name="isHidden"/> is as in
    /// <see cref="GetOnlyType"/>.
    /// </summary>
    public bool ReportAmbiguousNestedType(DiagnosticBag diagnostics, NamedType outer, NamedType nested, TextSpan span, Scope scope, Func<string, bool>? isHidden = null)
    {
        if (programTypes.FindAmbiguousNestedType(outer, nested, scope, isTypeName: isHidden is null) is not { } other)
            return false;

        ReportAmbiguousNestedType(diagnostics, nested, other, span, scope, isHidden);
        return true;
    }

    /// <summary>Suggests a name for one that <paramref name="namespace"/> does not have.</summary>
    public ImmutableArray<DiagnosticNote> NotesOnSimilarIn(DiagnosticBag diagnostics, string @namespace, TextSpan span, string written)
        => NotesOnSimilar(
            diagnostics,
            span,
            written,
            programTypes.NamesIn(@namespace),
            name => programTypes.FindType(@namespace, name) is not null || programTypes.HasNamespace(@namespace.Length == 0 ? name : $"{@namespace}.{name}"));

    /// <summary>Gets the names that may mean a type or namespace in <paramref name="scope"/>, also those that the types around it inherit.</summary>
    public IEnumerable<string> NamesOfTypesIn(Scope scope)
        => programTypes.NamesOfTypes(scope).Concat(scope.TypesWithNestedAround.SelectMany(around => members.NamesOf(NamedType.Of(around, core))));

    private TypeSymbol BindTypeName(DiagnosticBag diagnostics, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope)
    {
        var type = UseNamedType(diagnostics, syntax, names, FindNamedTypes(diagnostics, syntax, names, scope));
        if (type == TypeSymbol.Error)
            unknownUses.Add(syntax, diagnostics);
        return type;
    }

    private TypeSymbol BindNullableType(DiagnosticBag diagnostics, NullableTypeSyntax syntax, Scope scope)
        => MadeNullable(BindElementType(diagnostics, syntax, scope));

    private TypeSymbol BindElementType(DiagnosticBag diagnostics, NullableTypeSyntax syntax, Scope scope)
    {
        var element = syntax.ElementType.WithoutParentheses();
        if (element.FindNames() is not { } names)
            return Bind(diagnostics, element, scope);

        return UseElementType(diagnostics, syntax, FindNamedTypes(diagnostics, element, names, scope));
    }

    /// <summary>Gets the last of the types, or reports why no value can have it.</summary>
    private TypeSymbol UseNamedType(DiagnosticBag diagnostics, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, ImmutableArray<NamedType> types)
    {
        if (types.IsEmpty)
            return TypeSymbol.Error;

        var type = types[^1];

        // 'BindReturnType' does not come here with it.
        if (type.Type == TypeSymbol.Nothing)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.NothingIsOnlyAReturnType, syntax.Span);
            return TypeSymbol.Error;
        }

        if (type.Definition?.Obstacle is { } obstacle)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, syntax.Span, DescribeType(obstacle));
            return TypeSymbol.Error;
        }

        ReportUsageNotices(diagnostics, types, names, types.Length);
        return type.Type;
    }

    /// <summary>
    /// Finds the type and the types around it that are named before it, outermost first, or none after an error.
    /// <paramref name="testOperator"/> is the one before the type, if there is any.
    /// </summary>
    private ImmutableArray<NamedType> FindNamedTypes(DiagnosticBag diagnostics, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope, string? testOperator = null)
    {
        var lookup = programTypes.LookUpTypeName(syntax, names, scope);
        if (lookup is TypeNameLookup.Found { Types: var types })
            return types;

        ReportNotFound(diagnostics, lookup, syntax, names, scope, testOperator);
        return [];
    }

    private void ReportMissingName(DiagnosticBag diagnostics, TypeNameLookup.Missing missing, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope, string? testOperator)
    {
        string[] parts = [.. names.Select(static name => name.Text)];
        var (types, next, isFirstMissing, hidden, isGeneric) = missing;
        if (testOperator is not null && types is [.., var target] && !target.IsWithoutValues && members.FindMemberOfObject(target, parts[next], scope) is not null)
        {
            var type = string.Join('.', parts[..next]);
            var (cast, access) = testOperator == "as?" ? ("as?", "?.") : ("as", ".");
            diagnostics.Report(
                DiagnosticDescriptors.Binder.TestedTypeHasNoNestedType,
                names[next].Span,
                type,
                parts[next],
                testOperator is "as" or "as?" ? "" : $"test for '{type}' and ",
                $"(... {cast} {TokenSpelling.InCode(type)}){access}{TokenSpelling.InCode(parts[next])}");
            return;
        }

        if (hidden is not null)
            diagnostics.Add(InaccessibleError(names[next].Span, parts[next], hidden, new UseSite(scope, Receiver: null)));
        else if (isGeneric && next == parts.Length - 1)
            diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, syntax.Span, DescribeType(MemberObstacle.GenericTypes));
        else if ((isFirstMissing && programTypes.IsInternalType(parts[0]) ? 0 : programTypes.FindInternalType(parts)) is { } index)
            diagnostics.Add(InternalTypeError(names[index].Name.Span, parts[index]));
        else
            diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedType, syntax.Span, NotesOnSimilarType(diagnostics, missing, syntax, names, scope), string.Join('.', parts));
    }

    private void ReportAmbiguousNestedType(DiagnosticBag diagnostics, NamedType nested, MetadataTypeSymbol other, TextSpan span, Scope scope, Func<string, bool>? isHidden = null)
        => diagnostics.Add(AmbiguousStaticError(
            nested.Definition!.Name, span, nested.Definition.DeclaringType!, other, type => FindNameIn(programTypes, type.SilkType, scope, isHidden)));

    private ImmutableArray<DiagnosticNote> NotesOnSimilarType(DiagnosticBag diagnostics, TypeNameLookup.Missing missing, TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> written, Scope scope)
    {
        // Without a type, the names may start with those of a namespace.
        string[] parts = [.. written.Select(static name => name.Text)];
        var at = missing.Next;
        while (missing.Types.IsEmpty && at < parts.Length - 1 && programTypes.HasNamespace(string.Join('.', parts[..(at + 1)])))
            at++;

        var names = missing.Types is [.., var outer] ? members.NamesOf(outer)
            : at == 0 ? NamesOfTypesIn(scope)
            : programTypes.NamesIn(string.Join('.', parts[..at]));
        return NotesOnSimilar(diagnostics, written[at].Span, parts[at], names, LeadsFurther);

        bool LeadsFurther(string name)
        {
            string[] others = [.. parts[..at], name, .. parts[(at + 1)..]];
            return programTypes.LookUpTypeInPlaceOf(syntax, others, hasTypeArguments: false, scope) is not TypeNameLookup.Missing { Next: var next }
                || next > at
                || at < parts.Length - 1 && programTypes.HasNamespace(string.Join('.', others[..(at + 1)]));
        }
    }
}
