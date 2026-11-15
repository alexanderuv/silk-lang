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
    /// Declares <paramref name="function"/> in the top-level scope, beside earlier overloads
    /// of its name when their parameter types differ. Reports and returns false when the
    /// name is taken by an overload with the same parameter types. A built-in function's
    /// name is free, since the built-in sits at an outer lookup level, and so is a type's,
    /// since types live in their own namespace.
    /// </summary>
    private bool TryDeclareFunction(FunctionSymbol function, FunctionDeclaration declaration)
    {
        var existing = _topLevelScope.LookupLocalValueCandidates(function.Name);
        if (existing.IsEmpty)
            return _topLevelScope.TryDeclareValue(function);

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

        _topLevelScope.AddValueCandidate(function);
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
    /// Gets the lookup levels of the functions <paramref name="name"/> refers to from
    /// <paramref name="scope"/>, innermost first: the functions of each scope, moving
    /// outward, that declares any under it, such as the program's top-level functions and
    /// then the built-ins.
    /// </summary>
    /// <remarks>
    /// A local variable or parameter of the name is not a candidate, since no value can be
    /// called yet, so it hides no function: a level hides an outer one only through a
    /// candidate the call fits (see <see cref="ResolveOverload"/>).
    /// </remarks>
    private static ImmutableArray<ImmutableArray<FunctionSymbol>> LookupFunctionLevels(Scope scope, string name)
    {
        var levels = ImmutableArray.CreateBuilder<ImmutableArray<FunctionSymbol>>();
        for (Scope? level = scope; level is not null; level = level.Parent)
        {
            var functions = level.LookupLocalValueCandidates(name).OfType<FunctionSymbol>().ToImmutableArray();
            if (!functions.IsEmpty)
                levels.Add(functions);
        }

        return levels.ToImmutable();
    }

    /// <summary>
    /// Binds the arguments of a call and chooses the overload it refers to. Arguments are
    /// bound in source order, even when they cannot be matched to parameters. Each is
    /// bound against the type of the parameter it fills, so a conditional's branches unify
    /// to it and their literals adapt to it. With a single candidate, that parameter is
    /// known before the arguments are bound. Otherwise the overload depends on the
    /// arguments' types: a conditional argument is tested against each candidate by a
    /// trial binding against its parameter's type, whose diagnostics are discarded, its
    /// own type comes from one more trial, and it is bound once the overload is chosen.
    /// Each argument's diagnostics are held back until every argument is bound, so they
    /// are reported in source order.
    /// </summary>
    private (List<BoundExpression> Arguments, OverloadResolution Resolution) BindArgumentsAndResolveOverload(
        CallExpression syntax, ImmutableArray<ImmutableArray<FunctionSymbol>> levels, BindingContext context)
    {
        var arguments = syntax.Arguments;
        if (levels is [[var only]])
        {
            // A name with a single candidate refers to it whatever the arguments.
            var parameterForArgument = ParameterForArgument(only, arguments);
            List<BoundExpression> boundForOnly = [.. arguments.Select((argument, i) =>
                BindExpression(argument.Expression, context, ArgumentUse(only, parameterForArgument, i)))];
            return (boundForOnly, new OverloadResolution(only, [only]));
        }

        List<BoundExpression> bound = new(arguments.Count);
        var diagnostics = new DiagnosticBag[arguments.Count];
        for (var i = 0; i < arguments.Count; i++)
        {
            var expression = arguments[i].Expression;
            diagnostics[i] = new DiagnosticBag();
            bound.Add(IsConditional(expression)
                ? TrialBinding(expression, null, context)
                : HoldingBack(diagnostics[i], () => BindExpression(expression, context)));
        }

        var names = ArgumentNames(arguments);
        var candidates = levels.SelectMany(static level => level).Where(static candidate => candidate != BuiltInFunctions.Print).ToList();
        bool ArgumentConvertsTo(int argument, TypeSymbol type)
        {
            var expression = arguments[argument].Expression;
            if (!IsConditional(expression))
                return CanConvert(bound[argument], type);

            var trial = TrialBinding(expression, type, context);
            if (trial.Type != TypeSymbol.Error)
                return CanConvert(trial, type);

            // A failed trial reported nothing, so its error type would fit any parameter. It
            // fits only when the argument fails against every candidate, as it does when the
            // error is the argument's own rather than the parameter type's.
            return candidates.All(candidate =>
                ArgumentMapping.Map(candidate.Parameters, names).ParameterForArgument is var parameters
                && (parameters[argument] < 0
                    || TrialBinding(expression, candidate.Parameters[parameters[argument]].Type, context).Type == TypeSymbol.Error));
        }

        var resolution = ResolveOverload(levels, arguments, bound, ArgumentConvertsTo);

        var parameters = resolution.Function is { } function ? ParameterForArgument(function, arguments) : [];
        for (var i = 0; i < arguments.Count; i++)
        {
            var expression = arguments[i].Expression;
            if (IsConditional(expression))
                bound[i] = HoldingBack(diagnostics[i], () => BindExpression(expression, context, ArgumentUse(resolution.Function, parameters, i)));
        }

        foreach (var argumentDiagnostics in diagnostics)
            _diagnostics.AddRange(argumentDiagnostics);

        return (bound, resolution);
    }

    /// <summary>
    /// Gets, for each argument, the index of the parameter of <paramref name="function"/>
    /// it fills, or <c>-1</c>; none for the built-in <c>Print</c>, which takes a value of
    /// any type.
    /// </summary>
    private static ImmutableArray<int> ParameterForArgument(FunctionSymbol function, SeparatedList<Argument> arguments)
        => function == BuiltInFunctions.Print ? [] : ArgumentMapping.Map(function.Parameters, ArgumentNames(arguments)).ParameterForArgument;

    /// <summary>
    /// Gets how argument <paramref name="argument"/> is used: converted to the type of the
    /// parameter it fills, or taking its own type when it fills none.
    /// </summary>
    private static ExpressionUse ArgumentUse(FunctionSymbol? function, ImmutableArray<int> parameterForArgument, int argument)
        => function is not null && argument < parameterForArgument.Length && parameterForArgument[argument] >= 0
            ? ExpressionUse.Expecting(function.Parameters[parameterForArgument[argument]].Type)
            : ExpressionUse.Value;

    /// <summary>
    /// Gets whether an argument is a conditional, whose type depends on the parameter it fills.
    /// </summary>
    private static bool IsConditional(Expression argument)
        => WithoutParentheses(argument) is IfExpression or WhenExpression or TernaryExpression;

    /// <summary>
    /// Binds a conditional argument in a trial, against <paramref name="expectedType"/>,
    /// or its own type when <see langword="null"/>, once per argument and type.
    /// </summary>
    private BoundExpression TrialBinding(Expression argument, TypeSymbol? expectedType, BindingContext context)
    {
        if (!_argumentTrials.TryGetValue((argument, expectedType), out var bound))
        {
            var use = expectedType is null ? ExpressionUse.Value : ExpressionUse.Expecting(expectedType);
            bound = Trial(() => BindExpression(argument, context, use));
            _argumentTrials.Add((argument, expectedType), bound);
        }

        return bound;
    }

    /// <summary>
    /// Binds with its diagnostics discarded. A function body it binds to infer a return
    /// type is bound once, so that body's diagnostics are held instead (see
    /// <see cref="ReportHeldInferenceDiagnostics"/>).
    /// </summary>
    private T Trial<T>(Func<T> bind)
    {
        var diagnostics = _diagnostics;
        _diagnostics = new DiagnosticBag();
        _trialDepth++;
        try
        {
            return bind();
        }
        finally
        {
            _trialDepth--;
            _diagnostics = diagnostics;
        }
    }

    /// <summary>
    /// Binds with its diagnostics reported into <paramref name="bag"/>, to be reported later.
    /// </summary>
    private T HoldingBack<T>(DiagnosticBag bag, Func<T> bind)
    {
        var diagnostics = _diagnostics;
        _diagnostics = bag;
        try
        {
            return bind();
        }
        finally
        {
            _diagnostics = diagnostics;
        }
    }

    /// <summary>
    /// Reports the diagnostics held from binding the body of <paramref name="function"/>
    /// in a trial, at the first call to it outside one.
    /// </summary>
    private void ReportHeldInferenceDiagnostics(FunctionSymbol function)
    {
        if (_trialDepth == 0 && _heldInferenceDiagnostics.Remove(function, out var held))
            _diagnostics.AddRange(held);
    }

    /// <summary>
    /// Chooses the overload a call refers to. Levels are tried innermost first, and the
    /// call takes the first that has an applicable candidate: one whose parameters the
    /// arguments fill, by arity and argument names, and whose parameter types each
    /// argument converts to implicitly. Among that level's applicable candidates, the call
    /// refers to the one more specific than every other (see <see cref="IsMoreSpecific"/>).
    /// When several are equally specific, those that fill no parameter from a default are
    /// preferred, and the call refers to the only one left, or is ambiguous between those
    /// left, whatever outer levels hold.
    /// </summary>
    /// <remarks>
    /// When no level has an applicable candidate, a name with a single candidate selects
    /// it, and so does a call that fits exactly one candidate by arity and names, so the
    /// call reports its argument problems against that function. A tie that an erroneous
    /// argument or parameter type may cause is not broken by defaults; it fails as
    /// following from that error.
    /// </remarks>
    /// <param name="levels">The lookup levels of the candidates, innermost first.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="boundArguments">The arguments bound with their own types.</param>
    /// <param name="argumentConvertsTo">Gets whether an argument, by index, converts implicitly to a type.</param>
    private static OverloadResolution ResolveOverload(
        ImmutableArray<ImmutableArray<FunctionSymbol>> levels,
        SeparatedList<Argument> arguments,
        IReadOnlyList<BoundExpression> boundArguments,
        Func<int, TypeSymbol, bool> argumentConvertsTo)
    {
        var names = ArgumentNames(arguments);
        List<Fit> fitting = [];
        foreach (var level in levels)
        {
            var levelFitting = level
                .Select(candidate => new Fit(candidate, ArgumentMapping.Map(candidate.Parameters, names)))
                .Where(static fit => fit.Mapping.Succeeded)
                .ToList();
            fitting.AddRange(levelFitting);

            var applicable = levelFitting.Where(fit => ArgumentTypesFit(fit, boundArguments, argumentConvertsTo)).ToList();
            if (applicable.Count == 0)
                continue;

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

        if (levels is [[var only]])
            return new(only, [only]);

        return fitting.Count == 1
            ? new(fitting[0].Function, [fitting[0].Function])
            : new(null, [], AreValuelessArgumentsAllThatFail(fitting, boundArguments, argumentConvertsTo));
    }

    /// <summary>
    /// Gets whether a call no overload accepts fails only because of arguments without a
    /// value: some candidate that fits by arity and names accepts every other argument.
    /// Each such argument is reported on its own.
    /// </summary>
    private static bool AreValuelessArgumentsAllThatFail(
        List<Fit> fitting, IReadOnlyList<BoundExpression> arguments, Func<int, TypeSymbol, bool> argumentConvertsTo)
        => arguments.Any(static argument => argument.Type == TypeSymbol.Unit)
            && fitting.Any(fit => Enumerable.Range(0, arguments.Count)
                .All(i => arguments[i].Type == TypeSymbol.Unit || Accepts(fit, i, arguments[i], argumentConvertsTo)));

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
    private static bool ArgumentTypesFit(Fit fit, IReadOnlyList<BoundExpression> arguments, Func<int, TypeSymbol, bool> argumentConvertsTo)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            if (!Accepts(fit, i, arguments[i], argumentConvertsTo))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets whether the parameter <paramref name="argument"/> fills accepts it: the
    /// argument converts implicitly to its type, or, for the built-in <c>Print</c>, which
    /// takes a value of any type, the argument is not of type <c>Unit</c>. A <c>Nothing</c>
    /// argument fits every parameter, as it does in <see cref="CanConvert"/>, and is
    /// reported once the call is bound.
    /// </summary>
    private static bool Accepts(Fit fit, int argument, BoundExpression expression, Func<int, TypeSymbol, bool> argumentConvertsTo)
        => fit.Function == BuiltInFunctions.Print
            ? expression.Type != TypeSymbol.Unit
            : argumentConvertsTo(argument, fit.ParameterTypeFor(argument));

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
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, callee.Span, CandidateNotes(candidates, callee), callee.Name);
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.AmbiguousCall, callee.Span, CandidateNotes(best, callee),
                callee.Name, best.Length);
        }
    }

    /// <summary>
    /// Gets a note for each candidate: at its declaration, or, for a built-in, which has no
    /// declaration to point at, at the call's <paramref name="callee"/>.
    /// </summary>
    private static ImmutableArray<DiagnosticNote> CandidateNotes(ImmutableArray<FunctionSymbol> candidates, IdentifierExpression callee)
        => [.. candidates.Select(candidate => candidate.Declaration is { } declaration
            ? new DiagnosticNote(declaration.Name.Span, $"Candidate: {SignatureWithNames(candidate)}")
            : new DiagnosticNote(callee.Span, $"Candidate: built-in {SignatureWithNames(candidate)}"))];

    private static Text.TextSpan DeclarationSpan(FunctionSymbol function) => function.Declaration?.Name.Span ?? default;

    /// <summary>
    /// For each argument in source order, its name, or <see langword="null"/> for a
    /// positional argument.
    /// </summary>
    private static string?[] ArgumentNames(SeparatedList<Argument> arguments)
        => [.. arguments.Select(static argument => argument.Name?.Value as string)];

    /// <summary>
    /// Renders <c>F(a: Int, b: String)</c>. The built-in <c>Print</c> renders its parameter
    /// as <c>Any</c>, the values it takes.
    /// </summary>
    private static string SignatureWithNames(FunctionSymbol function)
        => $"{function.Name}({string.Join(", ", function.Parameters.Select(p => $"{p.Name}: {ParameterTypeName(function, p)}"))})";

    private static string ParameterTypeName(FunctionSymbol function, ParameterSymbol parameter)
        => function == BuiltInFunctions.Print ? "Any" : parameter.Type.Name;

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
