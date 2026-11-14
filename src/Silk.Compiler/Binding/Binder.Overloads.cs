using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Overloads: several top-level functions declared under one name, and the choice
/// among them at a call.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Declares <paramref name="function"/> in the global scope, beside earlier overloads
    /// of its name when their parameter types differ. Reports and returns false when the
    /// name is taken by something it cannot overload, or by an overload with the same
    /// parameter types.
    /// </summary>
    private bool TryDeclareFunction(FunctionSymbol function, FunctionDeclaration declaration)
    {
        var existing = _globalScope.LookupLocalCandidates(function.Name);
        if (existing.IsEmpty)
            return _globalScope.TryDeclare(function);

        // Built-ins and types keep their names to themselves.
        if (!existing.All(static symbol => symbol is FunctionSymbol { IsBuiltIn: false }))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, declaration.Name.Span, function.Name);
            return false;
        }

        foreach (var symbol in existing)
        {
            var overload = (FunctionSymbol)symbol;
            if (!HaveSameParameterTypes(overload, function))
                continue;

            _diagnostics.Report(
                DiagnosticDescriptors.Binder.DuplicateOverload,
                declaration.Name.Span,
                notes: [new DiagnosticNote(DeclarationSpan(overload), $"Previous declaration of '{SignatureWithNames(overload)}'")],
                SignatureWithTypes(function));
            return false;
        }

        _globalScope.AddCandidate(function);
        return true;
    }

    /// <summary>
    /// Gets whether two functions have the same CLR signature as far as overloading goes:
    /// the same parameter types in the same order. A parameter whose type failed to bind
    /// has already been reported, so it never makes a duplicate.
    /// </summary>
    private static bool HaveSameParameterTypes(FunctionSymbol first, FunctionSymbol second)
    {
        if (first.Parameters.Count != second.Parameters.Count)
            return false;

        for (var i = 0; i < first.Parameters.Count; i++)
        {
            var type = first.Parameters[i].Type;
            if (type == TypeSymbol.Error || type != second.Parameters[i].Type)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets the functions <paramref name="name"/> refers to from <paramref name="scope"/>:
    /// every candidate of the innermost scope that declares it, or none when that scope
    /// declares something other than functions under it.
    /// </summary>
    private static ImmutableArray<FunctionSymbol> LookupFunctions(Scope scope, string name)
    {
        var candidates = scope.LookupCandidates(name);
        return candidates.All(static symbol => symbol is FunctionSymbol)
            ? ImmutableArray.CreateRange(candidates, static symbol => (FunctionSymbol)symbol)
            : [];
    }

    /// <summary>
    /// Chooses the overload a call refers to: the only candidate whose parameters its
    /// arguments fill, by arity and argument names. A name with a single candidate always
    /// selects it, so the call reports its argument problems against that function.
    /// </summary>
    private static OverloadResolution ResolveOverload(ImmutableArray<FunctionSymbol> candidates, SeparatedList<Argument> arguments)
    {
        if (candidates.Length == 1)
            return new(candidates[0], candidates);

        var names = ArgumentNames(arguments);
        var applicable = candidates.Where(candidate => ArgumentMapping.Map(candidate.Parameters, names).Succeeded).ToImmutableArray();
        return new(applicable.Length == 1 ? applicable[0] : null, applicable);
    }

    /// <summary>
    /// Reports a call that no overload, or more than one, accepts, with a note at each
    /// candidate considered.
    /// </summary>
    private void ReportOverloadResolutionFailure(
        IdentifierExpression callee,
        ImmutableArray<FunctionSymbol> candidates,
        ImmutableArray<FunctionSymbol> applicable)
    {
        if (applicable.IsEmpty)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, callee.Span, CandidateNotes(candidates), callee.Name);
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.AmbiguousCall, callee.Span, CandidateNotes(applicable),
                callee.Name, applicable.Length);
        }
    }

    private static ImmutableArray<DiagnosticNote> CandidateNotes(ImmutableArray<FunctionSymbol> candidates)
        => [.. candidates.Select(candidate => new DiagnosticNote(DeclarationSpan(candidate), $"Candidate: {SignatureWithNames(candidate)}"))];

    private static Text.TextSpan DeclarationSpan(FunctionSymbol function) => function.Declaration?.Name.Span ?? default;

    /// <summary>
    /// For each argument in source order, its name, or <see langword="null"/> for a
    /// positional argument.
    /// </summary>
    private static string?[] ArgumentNames(SeparatedList<Argument> arguments)
        => [.. arguments.Select(static argument => argument.Name?.Value as string)];

    /// <summary>Renders <c>F(a: Int, b: String)</c>.</summary>
    private static string SignatureWithNames(FunctionSymbol function)
        => $"{function.Name}({string.Join(", ", function.Parameters.Select(static p => $"{p.Name}: {p.Type.Name}"))})";

    /// <summary>Renders <c>F(Int, String)</c>.</summary>
    private static string SignatureWithTypes(FunctionSymbol function)
        => $"{function.Name}({string.Join(", ", function.Parameters.Select(static p => p.Type.Name))})";

    /// <summary>
    /// The outcome of choosing among the overloads of a name.
    /// </summary>
    /// <param name="Function">The overload the call refers to, or <see langword="null"/> when none or several fit.</param>
    /// <param name="Applicable">The candidates whose parameters the arguments fill.</param>
    private readonly record struct OverloadResolution(FunctionSymbol? Function, ImmutableArray<FunctionSymbol> Applicable);
}
