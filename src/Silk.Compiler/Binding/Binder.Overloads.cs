using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;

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
    /// more specific than every other (see <see cref="IsMoreSpecific"/>). When several are
    /// equally specific, those that fill no parameter from a default are preferred, and
    /// the call refers to the only one left, or is ambiguous between those left.
    /// </summary>
    /// <remarks>
    /// A name with a single candidate always selects it, and so does a call that fits
    /// exactly one candidate by arity and names but none by type, so the call reports its
    /// argument problems against that function. A tie that an erroneous argument or
    /// parameter type may cause is not broken by defaults; it fails as following from
    /// that error.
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
                : new(null, [], AreValuelessArgumentsAllThatFail(fitting, boundArguments));
        }

        // The candidates no other is more specific than: the one the call refers to, or
        // those it is ambiguous between.
        var best = applicable.Where(fit => !applicable.Any(other => IsMoreSpecific(other, fit, boundArguments))).ToList();
        if (best.Count == 1)
            return new(best[0].Function, [best[0].Function]);

        // A tie an earlier error may cause is left unbroken: fixing that error could make
        // any of the tied candidates, with or without defaults, the right one.
        if (IsAmbiguityFromErrors(best, boundArguments))
            return new(null, [.. best.Select(static fit => fit.Function)], FollowsFromErrors: true);

        // On a tie, the candidates that fill no parameter from a default win.
        if (best.Where(static fit => !fit.FillsFromADefault).ToList() is { Count: > 0 } withoutDefaults)
            best = withoutDefaults;

        return best.Count == 1
            ? new(best[0].Function, [best[0].Function])
            : new(null, [.. best.Select(static fit => fit.Function)]);
    }

    /// <summary>
    /// Gets whether a call no overload accepts fails only because of arguments without a
    /// value: some candidate that fits by arity and names accepts every other argument.
    /// Each such argument is reported on its own.
    /// </summary>
    private static bool AreValuelessArgumentsAllThatFail(List<Fit> fitting, IReadOnlyList<BoundExpression> arguments)
        => arguments.Any(static argument => argument.Type == TypeSymbol.Unit)
            && fitting.Any(fit => Enumerable.Range(0, arguments.Count)
                .All(i => arguments[i].Type == TypeSymbol.Unit || CanConvert(arguments[i], fit.ParameterTypeFor(i))));

    /// <summary>
    /// Gets whether an ambiguity between <paramref name="tied"/> may follow from an error
    /// already reported: at some argument, the argument or a tied candidate's parameter
    /// type failed to bind, and the tied candidates' parameter types there may differ.
    /// Fixing that error could then make the argument match one of them exactly.
    /// </summary>
    private static bool IsAmbiguityFromErrors(List<Fit> tied, IReadOnlyList<BoundExpression> arguments)
        => Enumerable.Range(0, arguments.Count).Any(i =>
            (arguments[i].Type == TypeSymbol.Error || tied.Any(fit => fit.ParameterTypeFor(i) == TypeSymbol.Error))
            && tied.Any(first => tied.Any(second => MayHaveDifferentParameterTypes(first, second, i))));

    /// <summary>
    /// Gets whether the parameters argument <paramref name="argument"/> fills in two
    /// candidates may have different types. Two parameter types that both failed to bind
    /// are the same only when they are written as the same name.
    /// </summary>
    private static bool MayHaveDifferentParameterTypes(Fit first, Fit second, int argument)
    {
        var firstType = first.ParameterTypeFor(argument);
        if (firstType != second.ParameterTypeFor(argument))
            return true;

        return firstType == TypeSymbol.Error
            && (WrittenTypeName(first, argument) is not { } name || name != WrittenTypeName(second, argument));
    }

    /// <summary>
    /// Gets the name the parameter argument <paramref name="argument"/> fills is declared
    /// with, when its type is written as a plain name.
    /// </summary>
    private static string? WrittenTypeName(Fit fit, int argument)
    {
        var parameter = fit.Mapping.ParameterForArgument[argument];
        return fit.Function.Declaration?.Parameters[parameter].Type is SimpleTypeSyntax { TypeArguments: null } simple
            ? simple.Name.Value as string
            : null;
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
    /// When an overload is selected, just that overload; otherwise the candidates the call
    /// is ambiguous between (the applicable candidates no other is more specific than,
    /// narrowed to those filling no parameter from a default when there are any), or none
    /// when no candidate is applicable.
    /// </param>
    /// <param name="FollowsFromErrors">
    /// Whether the call fails only as a consequence of errors reported on their own: an
    /// ambiguity left by an erroneous argument or parameter type (decided before the tie is
    /// broken by defaults, so such a tie is never broken), or no overload fitting
    /// only because of arguments without a value. The failure is then not reported.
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

        /// <summary>Gets whether some parameter receives no argument, and so takes its default.</summary>
        public bool FillsFromADefault => Mapping.ArgumentForParameter.Contains(-1);
    }
}
