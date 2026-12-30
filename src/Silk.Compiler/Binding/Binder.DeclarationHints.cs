using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>
/// The advice of errors about declarations that are nearly right: what to write instead. Done literally, it gives a program that
/// compiles, or leads to an error about another mistake. Where that is not sure, there is none.
/// </summary>
internal sealed partial class Binder
{
    private const string EntryPointName = "Main";

    // The errors about top-level properties that an initializer uses too early (see BoundProgram.EarlyUses).
    private readonly List<(PropertySymbol Used, PropertySymbol Initialized, Diagnostic Error)> _earlyUses = [];

    /// <summary>
    /// Binds <paramref name="value"/> as what <paramref name="function"/>, which <see cref="FunctionSymbol.LacksReturnType"/>, returns, and
    /// adds a note to the error of that: which return type to add. There is none if a method that it overrides or implements returns nothing.
    /// In an override that has been reported for the missing type, any value is right.
    /// </summary>
    private BoundExpression BindReturnWithoutType(BoundExpression value, FunctionSymbol function)
    {
        if (_checks.IsReportedWithoutReturnType(function))
            return new BoundErrorExpression(value.Syntax!);

        var count = _diagnostics.Count;
        var converted = BindConversion(value, function.ReturnType);
        if (_diagnostics.HasErrorsAfter(count)
            && value.Type != TypeSymbol.Null
            && function is { IsMarkedOverride: false, Implemented.Count: 0 }
            && (function is not { Name: EntryPointName, EnclosingType: null } || value.Type == TypeSymbol.Int)
            && FindInCode(_types, value.Type, _types.BodyScopeOf(function.EnclosingType)) is { } written)
        {
            _diagnostics.AddNoteToErrorAfter(count, new(function.GetDeclaration().Name.Span, $"'{function.DisplayName}' has no return type; add ': {written}'"));
        }

        return converted;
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
                case BoundIfExpression { Else: not null } or BoundWhenExpression { Else: not null } or BoundTryExpression when statement.Type == TypeSymbol.Unit:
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
        if (_topLevelScope.LookupLocalValueCandidates(EntryPointName).Any() || _types.Find(EntryPointName) is not null)
            return [];

        FunctionDeclaration[] functions = [.. unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function.TypeParameters is null && IsLikeMain(function.Name.Value))];
        if (functions.Length > 0)
        {
            return FindOnly(functions, static function => function.Parameters.Count == 0) is { } function
                ? [new(function.Name.Span, $"'{function.Name.Value}' is not the entry point; name it '{EntryPointName}'")]
                : [];
        }

        MethodSymbol[] methods = [.. _types.InOrder.SelectMany(static type => type.Methods).Where(static method => method.Declaration is not null && IsLikeMain(method.Name))];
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
}
