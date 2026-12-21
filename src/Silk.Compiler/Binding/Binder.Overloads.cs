using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Overloads: several top-level functions, or .NET methods of a type, under one name, and
/// the choice among them at a call.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Declares <paramref name="function"/> in the top-level scope, beside earlier overloads
    /// of its name when their parameter types or modifiers differ. Reports and returns false
    /// when the name is taken by an overload with the same ones. A built-in function's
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
            if (!HaveSameSignature(overload, function))
                continue;

            _diagnostics.Report(
                DiagnosticDescriptors.Binder.DuplicateOverload,
                declaration.Name.Span,
                notes: [new DiagnosticNote(DeclarationSpan(overload), $"Previous declaration of '{SignatureWithNames(overload, new TypeNames(TypesIn(overload)))}'")],
                SignatureWithTypes(function));
            return false;
        }

        _topLevelScope.AddValueCandidate(function);
        return true;
    }

    /// <summary>
    /// Gets whether two functions have the same CLR signature as far as overloading goes:
    /// the same parameter types and modifiers in the same order. A parameter whose type
    /// failed to bind has already been reported, so it never makes a duplicate.
    /// </summary>
    private static bool HaveSameSignature(FunctionSymbol first, FunctionSymbol second)
    {
        if (first.Parameters.Count != second.Parameters.Count)
            return false;

        for (var i = 0; i < first.Parameters.Count; i++)
        {
            var (parameter, other) = (first.Parameters[i], second.Parameters[i]);
            if (parameter.Type == TypeSymbol.Error || parameter.Type != other.Type)
                return false;

            if (parameter.IsVararg != other.IsVararg || parameter.IsRef != other.IsRef)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets the lookup levels of the functions <paramref name="name"/> refers to, innermost
    /// first: the program's top-level functions, if any, and then the built-ins.
    /// </summary>
    /// <remarks>
    /// A local variable or parameter of the name is not a candidate, since no value can be
    /// called yet, so it hides no function: a level hides an outer one only through a
    /// candidate the call fits (see <see cref="ResolveOverload"/>).
    /// </remarks>
    private List<FunctionLevel> LookupFunctionLevels(string name)
    {
        FunctionLevel[] levels = [new(LookupLevel.Program, FunctionsOf(_topLevelScope)), new(LookupLevel.BuiltIn, FunctionsOf(_globalScope))];
        return [.. levels.Where(static level => level.Functions.Any())];

        IEnumerable<FunctionSymbol> FunctionsOf(Scope scope) => scope.LookupLocalValueCandidates(name).OfType<FunctionSymbol>();
    }

    /// <summary>
    /// Binds the arguments of a call, in source order, and chooses the overload it refers
    /// to. Without a conditional argument, each argument has one type whatever the
    /// overload, so the arguments are bound first. A conditional argument is bound against
    /// the type of the parameter it fills, so its branches unify to it and its literals
    /// adapt to it. With a single candidate, that parameter is known before the arguments
    /// are bound. Otherwise the overload is chosen from trial bindings whose diagnostics
    /// are discarded, a conditional argument being tested against each candidate by a
    /// trial against its parameter's type, and then every argument is bound against the
    /// chosen overload. A call ambiguous between several overloads binds its arguments
    /// against the first of them, which they all fit, so that only the ambiguity is
    /// reported.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="candidates">
    /// The candidates. The .NET methods that no program can use only explain why no candidate
    /// accepts the arguments (rule 10.4.3).
    /// </param>
    /// <param name="context">The context at the call.</param>
    private (List<BoundExpression> Arguments, OverloadResolution Resolution) BindArgumentsAndResolveOverload(
        SeparatedList<Argument> arguments,
        Candidates candidates,
        BindingContext context)
    {
        var (levels, unusable) = candidates;
        if (!arguments.Any(static argument => IsConditional(argument.Expression)))
        {
            List<BoundExpression> boundFirst = [.. arguments.Select(argument => BindArgument(argument.Expression, ExpressionUse.Value, context))];
            return (boundFirst, ResolveOverload(levels, unusable, arguments, boundFirst, (i, type) => CanConvert(boundFirst[i], type), static _ => false));
        }

        // A name with a single candidate refers to it whatever the arguments, unless it is also
        // the name of a type whose constructors are not known.
        var resolution = levels is [[var only]] && unusable.IsEmpty && candidates.UnresolvedType is null && only is not MetadataFunction { Hiders.IsEmpty: false }
            ? new OverloadResolution(only, [only])
            : ResolveOverloadByTrials(arguments, levels, unusable, context);

        // What a type that is not known creates may take a conditional of any type.
        var uses = candidates.UnresolvedType is { } type && RefersToAType(resolution, type)
            ? [.. arguments.Select(static _ => ExpressionUse.Expecting(TypeSymbol.Error))]
            : (resolution.Function ?? resolution.Best.FirstOrDefault()) is { } function ? ArgumentUses(function, arguments) : null;
        List<BoundExpression> bound = [.. arguments.Select((argument, i) =>
            BindArgument(argument.Expression, uses?[i] ?? ExpressionUse.Value, context))];
        return (bound, resolution);
    }

    /// <summary>
    /// Chooses among several candidates by trial bindings of the arguments: each
    /// argument's own type, and, for a conditional argument, whether its branches convert
    /// to each candidate's parameter type when bound against it.
    /// </summary>
    private OverloadResolution ResolveOverloadByTrials(
        SeparatedList<Argument> arguments,
        ImmutableArray<ImmutableArray<FunctionSymbol>> levels,
        ImmutableArray<MetadataFunction> unusable,
        BindingContext context)
    {
        List<ArgumentTrial> ownTypeTrials = [.. arguments.Select(argument => BindInTrial(argument.Expression, null, context))];
        List<BoundExpression> boundWithOwnTypes = [.. ownTypeTrials.Select(static trial => trial.Bound)];

        bool ArgumentConvertsTo(int argument, TypeSymbol type)
        {
            var expression = arguments[argument].Expression;
            if (!IsConditional(expression))
                return CanConvert(boundWithOwnTypes[argument], type);

            // Bound against a type, a conditional takes it, and converts each branch to it;
            // the candidate fits only when every branch converts. A conditional that fails
            // to bind for another reason fits every candidate, as an erroneous argument does.
            var trial = BindInTrial(expression, type, context).Value;
            return trial.Type == TypeSymbol.Error || CanSettle(trial, type);
        }

        return ResolveOverload(levels, unusable, arguments, boundWithOwnTypes, ArgumentConvertsTo,
            argument => HasNoTypeOfItsOwn(ownTypeTrials[argument].Value));
    }

    /// <summary>
    /// Gets whether an argument, bound with its own type, has none only because it is a
    /// conditional whose branches do not unify: every branch has a value, none of them
    /// erroneous, and binding the conditional against a type they all convert to would
    /// report nothing. A conditional that failed for another reason is erroneous instead.
    /// </summary>
    private static bool HasNoTypeOfItsOwn(FlexibleValue argument)
        => argument is FlexibleIf or FlexibleWhen && argument.Type == TypeSymbol.Error && HasOnlyValuedBranches(argument);

    /// <summary>
    /// Gets whether every expression <paramref name="value"/> ends in has a value or never
    /// completes: none is erroneous, of type <c>Unit</c>, or a conditional without one.
    /// </summary>
    private static bool HasOnlyValuedBranches(FlexibleValue value) => value switch
    {
        SettledValue settled => settled.Type.HasValue || settled.Type == TypeSymbol.Nothing,
        FlexibleBlock block => block.Value is { } blockValue && HasOnlyValuedBranches(blockValue),
        FlexibleIf { Else: null } => false,
        _ => value.Type != TypeSymbol.Unit && Branches(value).All(HasOnlyValuedBranches),
    };

    /// <summary>
    /// Gets the type that an argument for <paramref name="parameter"/> of <paramref name="function"/>
    /// converts to: that of the parameter, but a .NET one of an array that may hold nulls also takes
    /// one that does not (rule 10.1.4).
    /// </summary>
    private static TypeSymbol ArgumentType(FunctionSymbol function, ParameterSymbol parameter)
        => function is MetadataFunction && parameter.Type is ArrayTypeSymbol array ? array.ForArgument : parameter.Type;

    /// <summary>
    /// Gets how each argument is used: converted to the type of the parameter of
    /// <paramref name="function"/> it fills, or taking its own type when it fills none.
    /// </summary>
    private static ExpressionUse[] ArgumentUses(FunctionSymbol function, SeparatedList<Argument> arguments)
    {
        var parameterForArgument = ArgumentMapping.Map(function.Parameters, ArgumentNames(arguments)).ParameterForArgument;
        return [.. arguments.Select((_, i) => i < parameterForArgument.Length && parameterForArgument[i] >= 0
            ? ExpressionUse.Expecting(ArgumentType(function, function.Parameters[parameterForArgument[i]]))
            : ExpressionUse.Value)];
    }

    /// <summary>
    /// Binds an argument of a call whose overload is chosen. Inside a trial, where only the
    /// result's type matters, the argument's own trial binding is reused, so calls nested
    /// in arguments are not bound again for every trial of the calls around them.
    /// </summary>
    private BoundExpression BindArgument(Expression argument, ExpressionUse use, BindingContext context)
        => _trialDepth == 0
            ? BindExpression(argument, context, use)
            : BindInTrial(argument, IsConditional(argument) ? use.ExpectedType : null, context).Bound;

    /// <summary>
    /// Gets whether an argument is a conditional, whose type depends on the parameter it fills.
    /// </summary>
    private static bool IsConditional(Expression argument)
        => WithoutParentheses(argument) is IfExpression or WhenExpression or TernaryExpression;

    /// <summary>
    /// Binds an argument in a trial, against <paramref name="expectedType"/>, or with its
    /// own type when <see langword="null"/>, once per argument and type: an argument binds
    /// the same wherever it is bound from.
    /// </summary>
    private ArgumentTrial BindInTrial(Expression argument, TypeSymbol? expectedType, BindingContext context)
    {
        if (_argumentTrials.TryGetValue((argument, expectedType), out var trial))
            return trial;

        // A trial's diagnostics are discarded. A function body it binds to infer a return
        // type is bound once, so that body's diagnostics are held instead (see
        // ReportHeldInferenceDiagnostics).
        var diagnostics = _diagnostics;
        (_diagnostics, _trialDepth) = (new DiagnosticBag(), _trialDepth + 1);
        var value = BindFlexible(argument, context, expectedType is null ? ExpressionUse.Value : ExpressionUse.Expecting(expectedType));
        trial = new ArgumentTrial(value, Settle(value));
        (_diagnostics, _trialDepth) = (diagnostics, _trialDepth - 1);

        _argumentTrials.Add((argument, expectedType), trial);
        return trial;
    }

    /// <summary>
    /// Reports the diagnostics held from binding the body of <paramref name="function"/>
    /// in a trial, at the first call to it outside a trial, where they would have been
    /// reported without trials.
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
    /// argument converts to implicitly. A candidate that takes an argument for a <c>ref</c>
    /// parameter, which only an argument marked with <c>&amp;</c> fits (rule 4.19.3), is
    /// considered only when no level has another applicable one, so that the unsupported
    /// parameter causes no further error. Among that level's applicable candidates, the call
    /// refers to the one more specific than every other (see <see cref="IsMoreSpecific"/>).
    /// When several are equally specific, those that fill no parameter from a default are
    /// preferred, and the call refers to the only one left, or is ambiguous between those
    /// left, whatever outer levels hold.
    /// </summary>
    /// <remarks>
    /// When no level has an applicable candidate, a name with a single candidate selects
    /// it, and so does a call that fits exactly one candidate by arity and names, so the
    /// call reports its argument problems against that function. A tie that an erroneous
    /// argument or parameter type, or an unsupported parameter modifier, may cause is not
    /// broken by defaults; it fails as following from that error. The call is instead about
    /// an unusable method when one would accept the arguments, or when only unusable
    /// methods fit it by arity and names.
    /// </remarks>
    /// <param name="levels">The lookup levels of the candidates, innermost first.</param>
    /// <param name="unusable">The .NET methods of the name that no program can use, which are not candidates.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="boundArguments">The arguments bound with their own types.</param>
    /// <param name="argumentConvertsTo">Gets whether an argument, by index, converts implicitly to a type.</param>
    /// <param name="hasNoTypeOfItsOwn">
    /// Gets whether an argument, by index, is a conditional without a type of its own (see
    /// <see cref="HasNoTypeOfItsOwn(FlexibleValue)"/>).
    /// </param>
    private OverloadResolution ResolveOverload(
        ImmutableArray<ImmutableArray<FunctionSymbol>> levels,
        ImmutableArray<MetadataFunction> unusable,
        SeparatedList<Argument> arguments,
        IReadOnlyList<BoundExpression> boundArguments,
        Func<int, TypeSymbol, bool> argumentConvertsTo,
        Func<int, bool> hasNoTypeOfItsOwn)
    {
        var names = ArgumentNames(arguments);
        List<List<Fit>> fittingByLevel = [.. levels.Select(level => FittingByArityAndNames(level, names))];

        // A .NET member that another hides is left out where that one fits (rule 4.17.6). They
        // have the same parameter types, so the arguments are tried against those of the hidden
        // one as the names and defaults of the other place them.
        MetadataFunction? FittingHider(Fit fit) => fit.Function is MetadataFunction { Hiders: var hiders }
            ? hiders.FirstOrDefault(hider => ArgumentMapping.Map(hider.Parameters, names) is { Succeeded: true } mapping
                && ArgumentTypesFit(fit with { Mapping = mapping }, boundArguments, argumentConvertsTo))
            : null;

        // The applicable candidates of the innermost level that has any, among those that
        // take, or do not take, an argument for a ref parameter.
        List<Fit>? InnermostApplicable(bool fillsARef) => fittingByLevel
            .Select(fits => fits
                .Where(fit => fit.FillsARefParameter == fillsARef && ArgumentTypesFit(fit, boundArguments, argumentConvertsTo) && FittingHider(fit) is null)
                .ToList())
            .FirstOrDefault(static applicable => applicable.Count > 0);

        if ((InnermostApplicable(fillsARef: false) ?? InnermostApplicable(fillsARef: true)) is { } applicable)
        {
            // The candidates no other is more specific than: the one the call refers to, or
            // those it is ambiguous between.
            var best = applicable.Where(fit => !applicable.Any(other => IsMoreSpecific(other, fit, boundArguments, hasNoTypeOfItsOwn))).ToList();
            if (best.Count == 1)
                return new(best[0].Function, [best[0].Function]);

            // A tie an earlier error may cause is left unbroken: fixing that error could make
            // any of the tied candidates, with or without defaults, the right one.
            if (IsAmbiguityFromErrors(best, boundArguments, hasNoTypeOfItsOwn))
                return new(null, [.. best.Select(static fit => fit.Function)], FollowsFromErrors: true);

            // On a tie, the candidates that fill no parameter from a default win.
            if (best.Where(static fit => !fit.FillsFromADefault).ToList() is { Count: > 0 } withoutDefaults)
                best = withoutDefaults;

            return best.Count == 1
                ? new(best[0].Function, [best[0].Function])
                : new(null, [.. best.Select(static fit => fit.Function)]);
        }

        List<Fit> fitting = [.. fittingByLevel.SelectMany(static fits => fits)];

        // Where only hidden members accept the arguments, the call is of a member that hides one,
        // and which is not a candidate: one that no program can use, or one of the other kind.
        var hider = fitting
            .Where(fit => ArgumentTypesFit(fit, boundArguments, argumentConvertsTo))
            .Select(FittingHider)
            .FirstOrDefault(static hider => hider is not null);
        if (hider is not null)
            return new(null, [], Unusable: hider.Obstacle is null ? null : hider, Hider: hider);
        var unusableFitting = FittingByArityAndNames(unusable, names);
        var unusableAccepting = unusableFitting
            .Where(fit => ArgumentTypesFit(fit, boundArguments, (i, type) => argumentConvertsTo(i, type) || IsArrayForParams(fit, i, boundArguments[i])))
            .ToList();
        if ((unusableAccepting.Count > 0 || fitting.Count > 0 ? unusableAccepting : unusableFitting) is { Count: > 0 } blocked)
            return new(null, [], Unusable: LeastBlocked(blocked.Select(static fit => (MetadataFunction)fit.Function)));

        if (levels is [[var only]])
            return new(only, [only], IsApplicable: false);

        return fitting.Count == 1
            ? new(fitting[0].Function, [fitting[0].Function], IsApplicable: false)
            : new(null, [], AreArgumentsReportedOnTheirOwnAllThatFail(fitting, boundArguments, argumentConvertsTo, hasNoTypeOfItsOwn));
    }

    /// <summary>
    /// Gets the functions whose parameters arguments named <paramref name="names"/> fill, by
    /// arity and names alone.
    /// </summary>
    private static List<Fit> FittingByArityAndNames<TFunction>(ImmutableArray<TFunction> functions, string?[] names)
        where TFunction : FunctionSymbol
        => [.. functions
            .Select(function => new Fit(function, ArgumentMapping.Map(function.Parameters, names)))
            .Where(static fit => fit.Mapping.Succeeded)];

    /// <summary>
    /// Gets whether <paramref name="expression"/> is the whole array of a C# <c>params</c>
    /// parameter, which takes its elements instead (rule 10.4.1).
    /// </summary>
    private static bool IsArrayForParams(Fit fit, int argument, BoundExpression expression)
        => fit.Function is MetadataMethod method
            && fit.Mapping.ParameterForArgument[argument] is var parameter
            && method.Parameters[parameter].IsVararg
            && method.ParameterTypes[parameter] is ArrayTypeSymbol { ElementType: var elementType }
            && expression.Type is ArrayTypeSymbol array
            && array.ElementType == elementType;

    /// <summary>
    /// Gets the one of <paramref name="functions"/>, which no program can use, that is closest
    /// to being usable, the first if there are several.
    /// </summary>
    private static MetadataFunction LeastBlocked(IEnumerable<MetadataFunction> functions)
        => functions.MinBy(static function => function.Obstacle?.Rank ?? throw new UnreachableException("An unusable function has an obstacle."))
            ?? throw new UnreachableException("There is an unusable function.");

    /// <summary>
    /// Gets whether a call no overload accepts fails only because of arguments reported
    /// on their own: some candidate that fits by arity and names accepts every other
    /// argument. An argument without a value is reported as having none, and a
    /// conditional without a type of its own, bound with no overload chosen, as having
    /// incompatible branches.
    /// </summary>
    private static bool AreArgumentsReportedOnTheirOwnAllThatFail(
        List<Fit> fitting,
        IReadOnlyList<BoundExpression> arguments,
        Func<int, TypeSymbol, bool> argumentConvertsTo,
        Func<int, bool> hasNoTypeOfItsOwn)
    {
        bool IsReportedOnItsOwn(int i) => arguments[i].Type == TypeSymbol.Unit || hasNoTypeOfItsOwn(i);

        var indices = Enumerable.Range(0, arguments.Count);
        return indices.Any(IsReportedOnItsOwn)
            && fitting.Any(fit => indices.All(i => IsReportedOnItsOwn(i) || Accepts(fit, i, argumentConvertsTo)));
    }

    /// <summary>
    /// Gets whether an ambiguity between <paramref name="tied"/> may follow from an error
    /// already reported: at some argument, the argument or a tied candidate's parameter
    /// type failed to bind, and the tied candidates' parameter types there may differ.
    /// Fixing that error could then make the argument match one of them exactly. A
    /// conditional without a type of its own is not an error: it fits each tied candidate.
    /// A tie between candidates whose <c>vararg</c> or <c>ref</c> parameters differ also
    /// counts as following from an error: those modifiers are reported as not yet
    /// supported, and could decide the call.
    /// </summary>
    private static bool IsAmbiguityFromErrors(List<Fit> tied, IReadOnlyList<BoundExpression> arguments, Func<int, bool> hasNoTypeOfItsOwn)
        => tied.Skip(1).Any(fit => !HaveSameModifiedParameters(tied[0].Function, fit.Function))
        || Enumerable.Range(0, arguments.Count).Any(i =>
            ((arguments[i].Type == TypeSymbol.Error && !hasNoTypeOfItsOwn(i)) || tied.Any(fit => fit.ParameterTypeFor(i) == TypeSymbol.Error))
            && tied.Any(first => tied.Any(second => MayHaveDifferentParameterTypes(first, second, i))));

    /// <summary>
    /// Gets whether two functions have the same <c>vararg</c> and <c>ref</c> parameters:
    /// the same modifiers and types at the same positions.
    /// </summary>
    private static bool HaveSameModifiedParameters(FunctionSymbol first, FunctionSymbol second)
    {
        static IEnumerable<(int, bool, bool, TypeSymbol)> Modified(FunctionSymbol function)
            => function.Parameters
                .Where(static parameter => parameter.IsVararg || parameter.IsRef)
                .Select(static parameter => (parameter.Ordinal, parameter.IsVararg, parameter.IsRef, parameter.Type));

        return Modified(first).SequenceEqual(Modified(second));
    }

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
            if (!Accepts(fit, i, argumentConvertsTo))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets whether the parameter <paramref name="argument"/> fills accepts it: the
    /// argument converts implicitly to its type.
    /// </summary>
    private static bool Accepts(Fit fit, int argument, Func<int, TypeSymbol, bool> argumentConvertsTo)
        => argumentConvertsTo(argument, ArgumentType(fit.Function, fit.ParameterFor(argument)));

    /// <summary>
    /// Gets whether <paramref name="first"/> is more specific than <paramref name="second"/>
    /// for these arguments, parameter by parameter (rule 4.17.2). No argument may fit its
    /// parameter in <paramref name="second"/> better than in <paramref name="first"/>, and at
    /// least one must fit better in <paramref name="first"/>.
    /// </summary>
    /// <param name="first">The candidate that may be more specific.</param>
    /// <param name="second">The candidate it is compared with.</param>
    /// <param name="arguments">The arguments bound with their own types.</param>
    /// <param name="hasNoTypeOfItsOwn">Gets whether an argument, by index, is a conditional without a type of its own.</param>
    private bool IsMoreSpecific(Fit first, Fit second, IReadOnlyList<BoundExpression> arguments, Func<int, bool> hasNoTypeOfItsOwn)
    {
        var better = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var type = hasNoTypeOfItsOwn(i) ? null : WithoutNullability(arguments[i].Type);

            // An erroneous argument fits all parameters alike.
            if (type == TypeSymbol.Error)
                continue;

            var (firstType, secondType) = (WithoutNullability(first.ParameterTypeFor(i)), WithoutNullability(second.ParameterTypeFor(i)));
            if (FitsBetter(type, secondType, firstType))
                return false;

            better |= FitsBetter(type, firstType, secondType);
        }

        return better;

        // What .NET says about the elements of an array does not choose the overload (rule 10.1.4).
        static TypeSymbol WithoutNullability(TypeSymbol type) => type is ArrayTypeSymbol array ? array.WithoutNullability : type;
    }

    /// <summary>
    /// Gets whether an argument of type <paramref name="argument"/>, which converts to both
    /// parameter types, fits <paramref name="first"/> better than <paramref name="second"/>: it
    /// matches it exactly, or else <paramref name="first"/> converts implicitly to
    /// <paramref name="second"/> and not the reverse, or else neither does, the argument and
    /// <paramref name="first"/> are integers and <paramref name="second"/> is a floating-point
    /// type.
    /// </summary>
    /// <param name="argument">
    /// The type of the argument, or <see langword="null"/> for a conditional without a type of its
    /// own, whose branches do not unify. It matches no parameter exactly.
    /// </param>
    /// <param name="first">The type of the parameter that the argument may fit better.</param>
    /// <param name="second">The type of the parameter it is compared with.</param>
    private bool FitsBetter(TypeSymbol? argument, TypeSymbol first, TypeSymbol second)
    {
        if (first == second || second == argument)
            return false;
        if (first == argument)
            return true;

        return (IsImplicitConversion(first, second), IsImplicitConversion(second, first)) switch
        {
            (true, false) => true,
            (false, false) => argument is { IsInteger: true } && first.IsInteger && second.NumericKind == NumericKind.FloatingPoint,
            _ => false,
        };
    }

    /// <summary>
    /// Reports a call that no overload accepts, with a note at every candidate, or one
    /// ambiguous between several equally specific overloads, with a note at each of them.
    /// </summary>
    /// <param name="name">Where the call names the function.</param>
    /// <param name="candidates">Every candidate, of which there is at least one.</param>
    /// <param name="best">The candidates the call is ambiguous between, or none if none accepts it.</param>
    private void ReportOverloadResolutionFailure(TextSpan name, ImmutableArray<FunctionSymbol> candidates, ImmutableArray<FunctionSymbol> best)
    {
        // Overloads share a name, but .NET ones that are inherited have different types.
        var displayName = candidates[0].DisplayName;
        if (best.IsEmpty)
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, name, CandidateNotes(candidates, name), displayName);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.AmbiguousCall, name, CandidateNotes(best, name), displayName, best.Length);
    }

    /// <summary>
    /// Gets a note for each candidate: at its declaration, or, for a built-in or .NET one,
    /// which has no declaration to point at, at <paramref name="name"/>, where the call names it.
    /// </summary>
    private static ImmutableArray<DiagnosticNote> CandidateNotes(ImmutableArray<FunctionSymbol> candidates, TextSpan name)
    {
        var typeNames = new TypeNames(candidates.SelectMany(TypesIn));
        return [.. candidates.Select(candidate => new DiagnosticNote(
            candidate.Declaration?.Name.Span ?? name,
            $"Candidate: {(candidate.CallKind == CallKind.Intrinsic ? "built-in " : "")}{SignatureWithNames(candidate, typeNames)}"))];
    }

    private static TextSpan DeclarationSpan(FunctionSymbol function) => function.Declaration?.Name.Span ?? default;

    /// <summary>
    /// For each argument in source order, its name, or <see langword="null"/> for a
    /// positional argument.
    /// </summary>
    private static string?[] ArgumentNames(SeparatedList<Argument> arguments)
        => [.. arguments.Select(static argument => argument.Name?.Value as string)];

    /// <summary>
    /// Renders <c>F(a: Int, vararg b: String)</c>, with the types named by <paramref name="typeNames"/>.
    /// </summary>
    private static string SignatureWithNames(FunctionSymbol function, TypeNames typeNames)
        => $"{NameOf(function, typeNames)}({string.Join(", ", function.Parameters.Select(p => $"{VarargPrefix(p)}{p.Name}: {ReferencePrefix(p)}{typeNames.Of(p.Type)}"))})";

    /// <summary>
    /// Gets the name of <paramref name="function"/> with that of the type that declares it, as
    /// <paramref name="typeNames"/> gives it.
    /// </summary>
    private static string NameOf(FunctionSymbol function, TypeNames typeNames)
        => function is MetadataFunction dotNet ? dotNet.NameWith(typeNames.Of(dotNet.DeclaringType.SilkType)) : function.DisplayName;

    /// <summary>Renders <c>F(Int, vararg String)</c>.</summary>
    private static string SignatureWithTypes(FunctionSymbol function)
    {
        var typeNames = new TypeNames(TypesIn(function));
        return $"{function.Name}({string.Join(", ", function.Parameters.Select(p => $"{VarargPrefix(p)}{ReferencePrefix(p)}{typeNames.Of(p.Type)}"))})";
    }

    /// <summary>
    /// Gets the types that the signature of <paramref name="function"/> shows: those of its
    /// parameters, and the one that declares it.
    /// </summary>
    private static IEnumerable<TypeSymbol> TypesIn(FunctionSymbol function)
    {
        var types = function.Parameters.Select(static parameter => parameter.Type);
        return function is MetadataFunction dotNet ? types.Append(dotNet.DeclaringType.SilkType) : types;
    }

    private static string VarargPrefix(ParameterSymbol parameter) => parameter.IsVararg ? "vararg " : "";

    private static string ReferencePrefix(ParameterSymbol parameter) => parameter.IsRef ? "ref " : parameter.IsIn ? "in " : "";

    /// <summary>
    /// The functions a name refers to at one lookup level.
    /// </summary>
    private readonly record struct FunctionLevel(LookupLevel Level, IEnumerable<FunctionSymbol> Functions);

    /// <summary>
    /// The functions, methods or constructors a call may refer to, or the indexers a subscript may.
    /// </summary>
    /// <param name="Levels">Those that can be used, by lookup level, innermost first, without empty levels.</param>
    /// <param name="Unusable">The .NET methods or indexers of the name that no program can use, which are not candidates.</param>
    private readonly record struct Candidates(ImmutableArray<ImmutableArray<FunctionSymbol>> Levels, ImmutableArray<MetadataFunction> Unusable)
    {
        /// <summary>
        /// Gets the type of the name when it is ambiguous, or that of an import that failed. The
        /// call is then one of a function only if a function accepts it, and constructors are
        /// candidates only to tell that. It is <see langword="null"/> for any other name.
        /// </summary>
        public TypeLookup? UnresolvedType { get; init; }
    }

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
    /// ambiguity left by an erroneous argument or parameter type, or by an unsupported
    /// parameter modifier (decided before the tie is broken by defaults, so such a tie is
    /// never broken), or no overload fitting only because of arguments without a value or
    /// conditional arguments without a type of their own. The failure is then not reported.
    /// </param>
    /// <param name="Unusable">
    /// When no overload is selected, the .NET method that no program can use and that
    /// explains why, or <see langword="null"/>.
    /// </param>
    /// <param name="Hider">
    /// When no overload is selected because the only ones that accept the arguments are hidden by
    /// a member that is not a candidate, that member, or <see langword="null"/>.
    /// </param>
    /// <param name="IsApplicable">
    /// Whether the selected overload accepts the arguments. One that does not is selected only
    /// so that the call reports its argument problems against it.
    /// </param>
    private readonly record struct OverloadResolution(
        FunctionSymbol? Function,
        ImmutableArray<FunctionSymbol> Best,
        bool FollowsFromErrors = false,
        MetadataFunction? Unusable = null,
        MetadataFunction? Hider = null,
        bool IsApplicable = true);

    /// <summary>
    /// A trial binding of a call argument, against a type or with its own.
    /// </summary>
    /// <param name="Value">The argument before it settles, whose branches, for a conditional, can each be tested against a type.</param>
    /// <param name="Bound">The argument settled on its type.</param>
    private readonly record struct ArgumentTrial(FlexibleValue Value, BoundExpression Bound);

    /// <summary>
    /// A candidate whose parameters a call's arguments fill, with the way they fill them.
    /// </summary>
    private readonly record struct Fit(FunctionSymbol Function, ArgumentMapping Mapping)
    {
        /// <summary>Gets the type of the parameter argument <paramref name="argument"/> fills.</summary>
        public TypeSymbol ParameterTypeFor(int argument) => ParameterFor(argument).Type;

        /// <summary>Gets the parameter argument <paramref name="argument"/> fills.</summary>
        public ParameterSymbol ParameterFor(int argument) => Function.Parameters[Mapping.ParameterForArgument[argument]];

        /// <summary>
        /// Gets whether some parameter receives no argument, and so takes its default. A
        /// <c>vararg</c> parameter without arguments is empty instead.
        /// </summary>
        public bool FillsFromADefault
        {
            get
            {
                var parameters = Function.Parameters;
                return Mapping.ArgumentForParameter.Index().Any(filled => filled.Item < 0 && !parameters[filled.Index].IsVararg);
            }
        }

        /// <summary>Gets whether some argument fills a <c>ref</c> parameter.</summary>
        public bool FillsARefParameter
        {
            get
            {
                var parameters = Function.Parameters;
                return Mapping.ParameterForArgument.Any(parameter => parameters[parameter].IsRef);
            }
        }
    }
}
