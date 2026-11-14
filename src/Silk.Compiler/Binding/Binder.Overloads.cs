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
    /// Chooses the overload a call refers to. The applicable candidates are those whose
    /// parameters the arguments fill, by arity and argument names, and whose parameter
    /// types each argument converts to implicitly. Among them, the call refers to the one
    /// more specific than every other (see <see cref="IsMoreSpecific"/>).
    /// </summary>
    /// <remarks>
    /// A name with a single candidate always selects it, and so does a call that fits
    /// exactly one candidate by arity and names but none by type, so the call reports its
    /// argument problems against that function.
    /// </remarks>
    private static OverloadResolution ResolveOverload(
        ImmutableArray<FunctionSymbol> candidates,
        SeparatedList<Argument> arguments,
        IReadOnlyList<BoundExpression> boundArguments)
    {
        if (candidates.Length == 1)
            return new(candidates[0], candidates);

        var names = ArgumentNames(arguments);
        var fitting = candidates
            .Select(candidate => new Fit(candidate, ArgumentMapping.Map(candidate.Parameters, names)))
            .Where(static fit => fit.Mapping.Succeeded)
            .ToList();

        var applicable = fitting.Where(fit => ArgumentTypesFit(fit, boundArguments)).ToList();
        if (applicable.Count == 0)
        {
            return fitting.Count == 1
                ? new(fitting[0].Function, [fitting[0].Function])
                : new(null, []);
        }

        // The candidates no other is more specific than: the one the call refers to, or
        // those it is ambiguous between.
        var best = applicable.Where(fit => !applicable.Any(other => IsMoreSpecific(other, fit, boundArguments))).ToList();
        if (best.Count == 1)
            return new(best[0].Function, [best[0].Function]);

        return new(null, [.. best.Select(static fit => fit.Function)], IsAmbiguityFromErrors(best, boundArguments));
    }

    /// <summary>
    /// Gets whether an ambiguity between <paramref name="tied"/> may follow from an error
    /// already reported: one of them has a parameter whose type failed to bind, or they
    /// differ in the type of a parameter an erroneous argument fills. Such a parameter
    /// fits any argument, and an erroneous argument fits any parameter.
    /// </summary>
    private static bool IsAmbiguityFromErrors(List<Fit> tied, IReadOnlyList<BoundExpression> arguments)
    {
        if (tied.Any(static fit => fit.Function.Parameters.Any(static p => p.Type == TypeSymbol.Error)))
            return true;

        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = i;
            if (arguments[argument].Type == TypeSymbol.Error
                && tied.Any(fit => fit.ParameterTypeFor(argument) != tied[0].ParameterTypeFor(argument)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether each argument converts implicitly to the type of the parameter it fills.
    /// </summary>
    private static bool ArgumentTypesFit(Fit fit, IReadOnlyList<BoundExpression> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            if (!CanConvert(arguments[i], fit.ParameterTypeFor(i)))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="first"/> is more specific than <paramref name="second"/>
    /// for these arguments: an exact match beats a widening, parameter by parameter. No
    /// argument may match its parameter's type exactly in <paramref name="second"/> but not
    /// in <paramref name="first"/>, and at least one must do so the other way round.
    /// </summary>
    private static bool IsMoreSpecific(Fit first, Fit second, IReadOnlyList<BoundExpression> arguments)
    {
        var better = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var firstIsExact = first.ParameterTypeFor(i) == arguments[i].Type;
            var secondIsExact = second.ParameterTypeFor(i) == arguments[i].Type;
            if (secondIsExact && !firstIsExact)
                return false;

            better |= firstIsExact && !secondIsExact;
        }

        return better;
    }

    /// <summary>
    /// Reports a call that no overload accepts, with a note at every candidate, or one
    /// ambiguous between several equally specific overloads, with a note at each of them.
    /// </summary>
    private void ReportOverloadResolutionFailure(
        IdentifierExpression callee,
        ImmutableArray<FunctionSymbol> candidates,
        ImmutableArray<FunctionSymbol> best)
    {
        if (best.IsEmpty)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, callee.Span, CandidateNotes(candidates), callee.Name);
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.AmbiguousCall, callee.Span, CandidateNotes(best),
                callee.Name, best.Length);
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
    /// <param name="Best">
    /// The applicable candidates no other is more specific than: the selected overload, or
    /// those the call is ambiguous between. Empty when no candidate is applicable.
    /// </param>
    /// <param name="FollowsFromErrors">
    /// Whether the call is ambiguous only as a consequence of errors already reported, so
    /// the ambiguity is not reported again.
    /// </param>
    private readonly record struct OverloadResolution(
        FunctionSymbol? Function,
        ImmutableArray<FunctionSymbol> Best,
        bool FollowsFromErrors = false);

    /// <summary>
    /// A candidate whose parameters a call's arguments fill, with the way they fill them.
    /// </summary>
    private readonly record struct Fit(FunctionSymbol Function, ArgumentMapping Mapping)
    {
        /// <summary>Gets the type of the parameter argument <paramref name="argument"/> fills.</summary>
        public TypeSymbol ParameterTypeFor(int argument) => Function.Parameters[Mapping.ParameterForArgument[argument]].Type;
    }
}
