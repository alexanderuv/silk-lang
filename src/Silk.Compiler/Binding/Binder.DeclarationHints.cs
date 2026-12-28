using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The advice of errors about declarations that are nearly right: what to write instead. Done literally, it gives a program that
/// compiles, or leads to an error about another mistake. Where that is not sure, there is none.
/// </summary>
internal sealed partial class Binder
{
    private const string EntryPointName = "Main";

    // What each function without a return type returns, with the error of a value, or null for a 'return' alone.
    private readonly Dictionary<FunctionSymbol, List<(BoundExpression? Value, Diagnostic? Error)>> _returnsWithoutType = [];
    // The overrides without a return type that have been reported because the overridden method has one.
    private readonly HashSet<FunctionSymbol> _overridesWithoutReturnType = [];
    // The errors about top-level properties that an initializer uses too early (see BoundProgram.EarlyUses).
    private readonly List<(PropertySymbol Used, PropertySymbol Initialized, Diagnostic Error)> _earlyUses = [];

    /// <summary>
    /// Gets whether <paramref name="function"/> has a body in braces and no return type, so that it returns nothing.
    /// </summary>
    private static bool LacksReturnType(FunctionSymbol function) => function.Declaration is { ReturnType: null, Body: BlockFunctionBody };

    /// <summary>
    /// Binds <paramref name="value"/>, or nothing, as what <paramref name="function"/>, which <see cref="LacksReturnType"/>, returns. In an
    /// override that has been reported for that, any value is right.
    /// </summary>
    private BoundExpression? BindReturnWithoutType(BoundExpression? value, FunctionSymbol function)
    {
        if (_overridesWithoutReturnType.Contains(function))
            return value?.Syntax is { } syntax ? new BoundErrorExpression(syntax) : value;

        var count = _diagnostics.Count;
        var converted = value is null ? null : BindConversion(value, function.ReturnType);
        if (!_returnsWithoutType.TryGetValue(function, out var returns))
            _returnsWithoutType.Add(function, returns = []);
        returns.Add((value, _diagnostics.Count > count ? _diagnostics.Last() : null));
        return converted;
    }

    /// <summary>
    /// Adds a note to the first error about a value that <paramref name="function"/>, whose body is bound, returns without a return type: which
    /// one to add. There is none if no type fits every <c>return</c>, or if a method that it overrides or implements returns nothing.
    /// </summary>
    private void NoteMissingReturnType(FunctionSymbol function)
    {
        if (!_returnsWithoutType.Remove(function, out var returns)
            || returns.Find(static returned => returned.Error is not null).Error is not { } error
            || returns.Exists(static returned => returned.Value is null || returned.Value.Type == TypeSymbol.Unit)
            || function is MethodSymbol { IsOverride: true } or { Implemented.IsEmpty: false })
        {
            return;
        }

        var values = returns.ConvertAll(static returned => returned.Value!);
        var type = values.Select(static value => value.Type).Where(static type => type.HasValue && type != TypeSymbol.Null && type != TypeSymbol.Error)
            .FirstOrDefault(type => values.TrueForAll(value => value.Type == TypeSymbol.Null || CanConvert(value, type)));
        if (type is not null && values.Exists(static value => value.Type == TypeSymbol.Null))
            type = MadeNullable(type);
        if (type is null || function is { Name: EntryPointName, EnclosingType: null } && type != TypeSymbol.Int)
            return;

        if (FindInCode(type, BodyScopeOf(function.EnclosingType)) is { } written)
            _diagnostics.AddNote(error, new(DeclarationOf(function).Name.Span, $"'{function.DisplayName}' has no return type; add ': {written}'"));
    }

    /// <summary>
    /// Gets where <c>return</c> is missing in <paramref name="body"/>, that of a function that returns <paramref name="returnType"/>: before
    /// its last statement, if that has a value of the type, or before the value in the only branch of it that has one. It only matters if the
    /// end of the body is reached.
    /// </summary>
    private TextSpan? FindMissingReturn(BoundBlockStatement? body, TypeSymbol returnType)
    {
        if (returnType == TypeSymbol.Unit || returnType == TypeSymbol.Error || body?.Statements is not [.., BoundExpressionStatement { Expression: var last }])
            return null;

        List<BoundExpression> values = [];
        if (!AddValues(last))
            return null;
        return values.Count switch
        {
            0 => null,
            1 => values[0].Syntax?.Span,
            _ => last.Syntax?.Span,
        };

        // Adds the values that a statement ends with, or returns false if one is missing or has another type.
        bool AddValues(BoundExpression statement)
        {
            switch (statement)
            {
                case var _ when statement.Type == TypeSymbol.Nothing:
                    return true;
                case BoundBlockExpression { Value: { } value }:
                    return AddValues(value);
                case BoundBlockExpression { Statements: [.., BoundExpressionStatement { Expression: var value }] }:
                    return AddValues(value);
                case BoundIfExpression { Else: not null } or BoundWhenExpression { Else: not null } when statement.Type == TypeSymbol.Unit:
                    return BranchesOf(statement).All(AddValues);
                // The value of '++' is not what it is written for.
                case BoundErrorExpression or BoundIncrementExpression:
                    return false;
                case var _ when statement.Type == TypeSymbol.Null ? returnType is NullableTypeSymbol : statement.Type.HasValue && CanConvert(statement, returnType):
                    values.Add(statement);
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Gets a note at the function of <paramref name="unit"/> that is meant to be the entry point, which is missing: one named <c>main</c>, or
    /// else a method. There is none if it is not clear which one it is.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnMissingMain(CompilationUnit unit)
    {
        if (_topLevelScope.LookupLocalValueCandidates(EntryPointName).Any() || _declaredTypes.ContainsKey(EntryPointName))
            return [];

        FunctionDeclaration[] functions = [.. unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function.TypeParameters is null && IsLikeMain(function.Name.Value))];
        if (functions.Length > 0)
        {
            return FindOnly(functions, static function => function.Parameters.Count == 0) is { } function
                ? [new(function.Name.Span, $"'{function.Name.Value}' is not the entry point; name it '{EntryPointName}'")]
                : [];
        }

        MethodSymbol[] methods = [.. _typesInOrder.SelectMany(static type => type.Methods).Where(static method => method.Declaration is not null && IsLikeMain(method.Name))];
        return FindOnly(methods, static method => method.Parameters.Count == 0) is { DeclaredAt: { } declaredAt } found
            ? [new(declaredAt, $"'{found.DeclaringType.Name}.{found.Name}' is a method; declare '{EntryPointName}' at the top level")]
            : [];

        static bool IsLikeMain(object? name) => EntryPointName.Equals(name as string, StringComparison.OrdinalIgnoreCase);

        static T? FindOnly<T>(T[] found, Predicate<T> isBetter) where T : class
        {
            if (found.Length > 1)
                found = Array.FindAll(found, isBetter);
            return found is [var only] ? only : null;
        }
    }

    /// <summary>
    /// Gets the advice for <paramref name="overload"/>, which has the parameter types of <paramref name="previous"/>, as the end of the error:
    /// an <c>init</c> block, if it is a constructor whose body can be one beside the primary constructor.
    /// </summary>
    private static string AdviceOnDuplicate(FunctionSymbol overload, FunctionSymbol previous)
        => overload is ConstructorSymbol { Syntax: { Call: null, Body: var body } }
            && previous is ConstructorSymbol { Syntax: null }
            && overload.Parameters.Select(static parameter => parameter.Name).SequenceEqual(previous.Parameters.Select(static parameter => parameter.Name))
            && !Contains(body, static node => node is ReturnExpression)
                ? "; for code that always runs, write 'init { ... }'"
                : "";

    /// <summary>
    /// Gets a note at <paramref name="span"/> that says how <paramref name="type"/> can have <paramref name="members"/>, of interfaces, beside
    /// what they are in conflict with, <paramref name="count"/> members in all, or none if the type cannot implement them explicitly (rule 4.10.6).
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnExplicitMembers(DeclaredTypeSymbol type, IReadOnlyList<ValueSymbol> members, int count, TextSpan span)
    {
        // In an interface, an explicit implementation would be a default for a member that has none.
        if (members.Any(member => DeclarationObstacleOf(member) is not null || type is InterfaceSymbol && IsAbstract(member)))
            return [];

        List<string> declarations = [];
        foreach (var member in members)
        {
            if (FindExplicitDeclaration(type, member, ParametersOrTypeInCode(member, type)) is not var (list, code))
                return [];
            if (members.Count == 1)
                return [new(span, $"To have both, {list}implement '{OwnerNameOf(member, type)}.{member.Name}' explicitly, as '{code}'")];
            // An example for each of several interfaces to list would be hard to read.
            if (list is not "")
                return [];
            declarations.Add($"'{code}'");
        }

        return [new(span, $"To have {(count == 2 ? "both" : "all")}, implement them explicitly, as {string.Join(" and ", declarations)}")];
    }

    /// <summary>
    /// Gets a note at <paramref name="span"/> with what the type is called that <paramref name="name"/>, which means nothing, is meant for: a
    /// type of C#, or one that is not imported. The other parameters are those of <see cref="NotesOnForeignType"/>.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnUnknownType(string name, TextSpan span, Func<NamedType, bool> fits, Scope scope, BindingContext? expression = null)
        => NotesOnForeignType(name, span, fits, scope, expression) is { IsEmpty: false } notes ? notes : NotesOnImport(name, span, fits);

    /// <summary>
    /// Gets a note at <paramref name="span"/> with what Silk calls the type that <paramref name="name"/>, which means nothing, is in C#, if
    /// <paramref name="fits"/> accepts it for the use. The other parameters are those of <see cref="FindNameIn"/>.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnForeignType(string name, TextSpan span, Func<NamedType, bool> fits, Scope scope, BindingContext? expression = null)
        => ForeignWords.Find(name) is { } inSilk
            && (_globalScope.LookupType(inSilk) is { } builtIn ? NamedTypeOf(builtIn) : FindType("System", inSilk)) is { } type
            && fits(type)
            && FindNameIn(type.Type, scope, expression) is { } written
                ? [new(span, ForeignWords.Advice(TokenSpelling.InCode(written)))]
                : [];

    /// <summary>
    /// Gets a note at <paramref name="span"/> with the imports that would give <paramref name="name"/>, which means nothing, a meaning: of
    /// the public types of the references that <paramref name="fits"/> accepts for the use. There is none if they are too many to choose from, or if
    /// the program has a nested type of the name, which may be meant.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnImport(string name, TextSpan span, Func<NamedType, bool> fits)
    {
        const int MaxShown = 3;
        string[] found =
        [
            .. _core.References.FindNamespacesWith(name)
                .Select(@namespace => FindType(@namespace, name, isGeneric: false))
                .OfType<NamedType>()
                .Where(type => type.Definition is { Obstacle: null } definition
                    && definition.UsageNotices.All(static notice => notice.Kind == UsageNoticeKind.Obsolete)
                    && fits(type))
                .Select(static type => $"'{TokenSpelling.InCode(type.FullName)}'")
                .Order(StringComparer.Ordinal),
        ];
        return found.Length > MaxShown || _typesInOrder.Exists(type => type.Name == name) ? []
            : found is [.. var others, var last] ? [new(span, $"import {(others.Length > 0 ? $"{string.Join(", ", others)} or " : "")}{last}")]
            : [];
    }

    /// <summary>
    /// Gets <paramref name="type"/> as code in <paramref name="scope"/> can write it, or <see langword="null"/> if it cannot, as with an array.
    /// </summary>
    private string? FindInCode(TypeSymbol type, Scope scope)
        => type.NonNullable is not ArrayTypeSymbol && FindNameIn(type, scope) is { } name ? TokenSpelling.InCode(name) : null;
}
