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
    // The constructors reported as duplicates of a function of their name that is declared before their
    // type. Which of the two a call that fits both means is not known.
    private readonly HashSet<FunctionSymbol> _duplicateConstructors = [];

    /// <summary>
    /// Declares <paramref name="function"/> at the top level or as a member of its type, beside
    /// earlier overloads of its name when their parameter types or modifiers differ. When an earlier
    /// overload has the same ones, reports the function and returns false. For a top-level function that
    /// may be the constructor of a type (rule 6.26.2), which is reported itself when its type is declared
    /// after the function. A built-in function's name is free, since the built-in sits at an outer lookup level.
    /// </summary>
    private bool TryDeclareFunction(FunctionSymbol function, FunctionDeclaration declaration)
    {
        if (FindDuplicate(function) is { } overload)
        {
            // Only the type of a constructor can be declared after the function.
            if (DeclarationSpan(overload).Start < declaration.Name.Span.Start)
            {
                ReportDuplicateOverload(function, overload);
                return false;
            }

            ReportDuplicateOverload(overload, function);
            _duplicateConstructors.Add(overload);
        }

        ScopeOf(function).AddValueCandidate(function);
        return true;
    }

    /// <summary>
    /// Reports that <paramref name="overload"/> has the name and signature of <paramref name="previous"/>,
    /// which is declared before it.
    /// </summary>
    private void ReportDuplicateOverload(FunctionSymbol overload, FunctionSymbol previous)
        => _diagnostics.Report(
            DiagnosticDescriptors.Binder.DuplicateOverload,
            DeclarationSpan(overload),
            notes: [new DiagnosticNote(
                DeclarationSpan(previous),
                $"{(previous is ConstructorSymbol ? "Constructor" : "Previous declaration of")} '{SignatureWithNames(previous, new TypeNames(TypesIn(previous)))}'")],
            SignatureWithTypes(overload));

    /// <summary>
    /// Finds the function declared beside <paramref name="function"/>, which is not declared yet, that
    /// has the same name and signature, the first in the source if there are several.
    /// </summary>
    private FunctionSymbol? FindDuplicate(FunctionSymbol function)
        => OverloadsOf(function).Where(other => HaveSameSignature(other, function)).MinBy(static other => DeclarationSpan(other).Start);

    /// <summary>
    /// Gets the functions declared so far under the name of <paramref name="function"/>, where it is
    /// declared. Those of a top-level function include the constructors of a type (rule 6.26.2).
    /// </summary>
    private IEnumerable<FunctionSymbol> OverloadsOf(FunctionSymbol function)
    {
        if (function is ConstructorSymbol constructor)
            return constructor.DeclaringType.Constructors;

        var declared = ScopeOf(function).LookupLocalValueCandidates(function.Name).OfType<FunctionSymbol>();
        return function is not MethodSymbol && _declaredTypes.GetValueOrDefault(function.Name) is DeclaredTypeSymbol type
            ? KnownConstructorsOf(type).Concat(declared)
            : declared;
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

            if (parameter.IsVararg != other.IsVararg || parameter.ReferenceKind != other.ReferenceKind)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets the lookup levels of the functions <paramref name="name"/> refers to, innermost
    /// first: the methods of the type that the code is in, those that it inherits from each class that it
    /// extends, from its interfaces and from <c>Any</c>, the program's top-level functions, and then the built-ins, without the
    /// levels that have none.
    /// </summary>
    /// <remarks>
    /// A local variable, parameter or property of the name is not a candidate, since no value can be
    /// called yet, so it hides no function: a level hides an outer one only through a
    /// candidate the call fits (see <see cref="ResolveOverload"/>).
    /// </remarks>
    private List<FunctionLevel> LookupFunctionLevels(string name, BindingContext context)
    {
        List<FunctionLevel> levels = [];
        if (context.EnclosingType is { } type)
        {
            var own = FunctionsOf(_memberScopes[type]).ToLookup(type.IsMethodOfAny);
            levels.Add(new(new(LookupLevel.Member), own[false].Where(static method => !IsAtLevelOfOverridden(method))));

            // The first level is that of the type itself, and the last that of `Any`, whose methods are those
            // that the scope has, unless a .NET class has them already.
            var inherited = MethodsOf(NamedTypeOf(type), name, isStatic: false, context.Scope);
            for (var i = 1; i < inherited.Count - 1; i++)
                levels.Add(new(new(LookupLevel.Inherited, i), inherited[i]));
            if (type is not ClassSymbol { DotNetBaseClass: not null })
                levels.Add(new(new(LookupLevel.Inherited, inherited.Count), own[true].Any() ? inherited[^1] : []));
        }

        levels.Add(new(new(LookupLevel.Program), FunctionsOf(_topLevelScope)));
        levels.Add(new(new(LookupLevel.BuiltIn), FunctionsOf(_globalScope)));
        return levels.FindAll(static level => level.Functions.Any());

        IEnumerable<FunctionSymbol> FunctionsOf(Scope scope) => scope.LookupLocalValueCandidates(name).OfType<FunctionSymbol>();
    }

    /// <summary>
    /// Binds the arguments of a call, in source order, and chooses the overload it refers
    /// to. Without a flexible argument, each argument has one type whatever the
    /// overload, so the arguments are bound first. A flexible one is a conditional or a member of
    /// the expected type, <c>.Monday</c>. It is bound against the type of the parameter it fills,
    /// so the branches of a conditional unify to it and its literals adapt to it, except that of
    /// <c>Print</c>, which takes its own type (see <see cref="ArgumentUses"/>). With a single
    /// candidate, whose parameters have only the names of one declaration (see
    /// <see cref="SameMethodDeclarations"/>), that parameter is known before the arguments are bound. Otherwise the overload is
    /// chosen from trial bindings whose diagnostics are discarded, a flexible argument being tested
    /// against each candidate by a trial against its parameter's type, and then every argument is
    /// bound against the chosen overload. A call ambiguous between several overloads binds its
    /// arguments against the first of them, which they all fit, so that only the ambiguity is
    /// reported. A member of the expected type fits by its name alone, so nothing is expected of it there.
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
        if (!arguments.Any(IsFlexible))
        {
            List<BoundExpression> boundFirst = [.. arguments.Select(argument => BindArgument(argument, ExpressionUse.Value, context))];
            return (boundFirst, ResolveOverload(
                candidates, arguments, boundFirst, [.. boundFirst.Select(static argument => (IReadOnlyList<TypeSymbol>)[argument.Type])],
                (i, type) => CanConvert(boundFirst[i], type), static _ => false));
        }

        // A name with a single candidate refers to it whatever the arguments, unless it is also
        // the name of a type whose constructors are not known, or may be that of another function,
        // or the arguments can have the parameter names of another declaration of the candidate.
        var resolution = candidates is { Levels: [[var only]], Unusable.IsEmpty: true, UnresolvedType: null, MayMissInherited: false, MayMissConstructors: false }
            && only is not MetadataFunction { Hiders.IsEmpty: false }
            && (ArgumentNames(arguments).All(static name => name is null) || SameMethodDeclarations(only, candidates).Count == 1)
            ? OverloadResolution.Of(ClosestNaming(only, ArgumentNames(arguments), candidates))
            : ResolveOverloadByTrials(arguments, candidates, context);

        // What a type that is not known creates may take a flexible argument of any type, and so may another function.
        var mayTakeAnyType = candidates.UnresolvedType is { } type && RefersToAType(resolution, type)
            || MayReferToUnknownFunction(resolution, candidates);
        // A member that is no candidate, but is why the call fails, still says what the arguments are for, if it accepts them.
        var uses = mayTakeAnyType || resolution is { Unusable: not null, IsApplicable: false }
            ? [.. arguments.Select(static _ => ExpressionUse.Expecting(TypeSymbol.Error))]
            : (resolution.Function ?? resolution.Best.FirstOrDefault() ?? resolution.Hider ?? resolution.Unusable) is { } function ? ArgumentUses(function, resolution.NamedBy ?? function, arguments) : null;
        var isAmbiguous = resolution is { Function: null, FollowsFromErrors: false };
        List<BoundExpression> bound = [.. arguments.Select((argument, i) => BindArgument(argument, UseOf(argument, i), context))];
        return (bound, resolution);

        ExpressionUse UseOf(Argument argument, int i)
            => uses is null || (isAmbiguous && EndsInImplicitMember(argument.Expression)) ? ExpressionUse.Misplaced : uses[i];
    }

    /// <summary>
    /// Chooses among several candidates by trial bindings of the arguments: each
    /// argument's own type, and, for a flexible argument, whether it, or each of its branches, converts
    /// to each candidate's parameter type when bound against it.
    /// </summary>
    private OverloadResolution ResolveOverloadByTrials(
        SeparatedList<Argument> arguments,
        Candidates candidates,
        BindingContext context)
    {
        List<ArgumentTrial> ownTypeTrials = [.. arguments.Select(argument => BindInTrial(argument, ExpressionUse.Value, context))];
        List<BoundExpression> boundWithOwnTypes = [.. ownTypeTrials.Select(static trial => trial.Bound)];

        bool ArgumentConvertsTo(int argument, TypeSymbol type)
        {
            if (!IsFlexible(arguments[argument]))
                return CanConvert(boundWithOwnTypes[argument], type);

            // Bound against a type, a conditional takes it, and converts each branch to it;
            // the candidate fits only when every branch converts. A conditional that fails
            // to bind for another reason fits every candidate, as an erroneous argument does. One that
            // is, or ends in, a member of the expected type fits only a type that has the member.
            var trial = BindInTrial(arguments[argument], ExpressionUse.Expecting(type), context).Value;
            return !LacksImplicitMember(trial, type, context.Scope) && (trial.Type == TypeSymbol.Error || CanSettle(trial, type));
        }

        return ResolveOverload(
            candidates, arguments, boundWithOwnTypes, [.. ownTypeTrials.Select(static trial => (IReadOnlyList<TypeSymbol>)[.. ValueTypes(trial.Value)])],
            ArgumentConvertsTo,
            argument => HasNoTypeOfItsOwn(ownTypeTrials[argument].Value));
    }

    /// <summary>
    /// Gets whether an argument, bound with its own type, has none only because it is a member of
    /// the expected type, or a conditional whose branches do not unify or end in such members: every
    /// branch has a value, none of them erroneous, and binding the conditional against a type they
    /// all convert to would report nothing. A conditional that failed for another reason is erroneous instead.
    /// </summary>
    private static bool HasNoTypeOfItsOwn(FlexibleValue argument)
        => ImplicitMemberOf(argument) is not null
            || argument is FlexibleIf or FlexibleWhen && argument.Type == TypeSymbol.Error && HasOnlyValuedBranches(argument);

    /// <summary>
    /// Gets whether every expression <paramref name="value"/> ends in has a value or never
    /// completes: none is erroneous, of type <c>Unit</c>, or a conditional without one.
    /// </summary>
    private static bool HasOnlyValuedBranches(FlexibleValue value) => value switch
    {
        SettledValue settled => ImplicitMemberOf(settled) is not null || settled.Type.HasValue || settled.Type == TypeSymbol.Nothing,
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
    /// <paramref name="function"/> it fills, or taking its own type when it fills none or that of
    /// <c>Print</c>, which has the type <c>Any</c> only to accept every value. One that fills none is reported.
    /// The arguments use the parameter names of <paramref name="namedBy"/>.
    /// </summary>
    private static ExpressionUse[] ArgumentUses(FunctionSymbol function, FunctionSymbol namedBy, SeparatedList<Argument> arguments)
    {
        var parameterForArgument = ArgumentMapping.Map(namedBy.Parameters, ArgumentNames(arguments)).ParameterForArgument;
        return [.. arguments.Select((_, i) => i < parameterForArgument.Length && parameterForArgument[i] >= 0
            ? UseFor(function.Parameters[parameterForArgument[i]])
            : ExpressionUse.Misplaced)];

        ExpressionUse UseFor(ParameterSymbol parameter) => function.Intrinsic == Intrinsic.Print
            ? ExpressionUse.Printed
            : ExpressionUse.Expecting(ArgumentType(function, parameter));
    }

    /// <summary>
    /// Binds an argument of a call whose overload is chosen. Inside a trial, where only the
    /// result's type matters, the argument's own trial binding is reused, so calls nested
    /// in arguments are not bound again for every trial of the calls around them.
    /// </summary>
    private BoundExpression BindArgument(Argument argument, ExpressionUse use, BindingContext context)
        => _trialDepth == 0
            ? Settle(BindFlexibleArgument(argument, use, context))
            : BindInTrial(argument, IsFlexible(argument) ? use : ExpressionUse.Value, context).Bound;

    /// <summary>
    /// Binds the value of an argument, without settling its type, or the variable after its <c>&amp;</c>.
    /// </summary>
    private FlexibleValue BindFlexibleArgument(Argument argument, ExpressionUse use, BindingContext context)
        => argument.Ampersand is null
            ? BindFlexible(argument.Expression, context, use)
            : new SettledValue(BindReferenceOperand(argument.Expression, context));

    /// <summary>
    /// Gets whether an argument is a conditional or a member of the expected type, also as an operand of
    /// <c>??</c>, whose type depends on the parameter it fills. One marked with <c>&amp;</c> is an error whatever its type is.
    /// </summary>
    private static bool IsFlexible(Argument argument)
        => argument.Ampersand is null
            && (WithoutParentheses(argument.Expression) is IfExpression or WhenExpression or TernaryExpression || EndsInImplicitMember(argument.Expression));

    /// <summary>
    /// Binds an argument in a trial, used as <paramref name="use"/> says, once per argument
    /// and use: an argument binds the same wherever it is bound from.
    /// </summary>
    private ArgumentTrial BindInTrial(Argument argument, ExpressionUse use, BindingContext context)
    {
        if (_argumentTrials.TryGetValue((argument, use), out var trial))
            return trial;

        // A trial's diagnostics are discarded. A function body it binds to infer a return
        // type is bound once, so that body's diagnostics are held instead (see
        // ReportHeldInferenceDiagnostics).
        var diagnostics = _diagnostics;
        (_diagnostics, _trialDepth) = (new DiagnosticBag(), _trialDepth + 1);
        var value = BindFlexibleArgument(argument, use, context);
        trial = new ArgumentTrial(value, Settle(value));
        (_diagnostics, _trialDepth) = (diagnostics, _trialDepth - 1);

        _argumentTrials.Add((argument, use), trial);
        return trial;
    }

    /// <summary>
    /// Reports the diagnostics held from binding the body or initializer of <paramref name="symbol"/>
    /// in a trial, at the first use of it outside a trial, where they would have been
    /// reported without trials.
    /// </summary>
    private void ReportHeldInferenceDiagnostics(ValueSymbol symbol)
    {
        if (_trialDepth == 0 && _heldInferenceDiagnostics.Remove(symbol, out var held))
            _diagnostics.AddRange(held);
    }

    /// <summary>
    /// Chooses the overload a call refers to. Levels are tried innermost first, and the
    /// call takes the first that has an applicable candidate: one whose parameters the
    /// arguments fill, by arity and argument names, and whose parameter types each
    /// argument converts to implicitly, or, if it is marked with <c>&amp;</c>, matches exactly
    /// (rule 4.19.3). An erroneous argument fits a parameter of any type. Its <c>&amp;</c>, or
    /// the absence of it, must fit too, unless that leaves no level with an applicable
    /// candidate. Among that level's applicable candidates, the call refers to the one
    /// more specific than every other (see <see cref="IsMoreSpecific"/>). Those of an interface come
    /// after those of the interfaces that extend it (see <see cref="WithoutExtended"/>).
    /// When several are equally specific, those that fill no parameter from a default are
    /// preferred, and then those that take arguments by value and not through an <c>in</c> or
    /// <c>ref readonly</c> parameter. The call refers to the only one left, or is ambiguous
    /// between those left, whatever outer levels hold.
    /// </summary>
    /// <remarks>
    /// When no level has an applicable candidate, a name with a single candidate selects
    /// it, and so does a call that fits exactly one candidate by arity and names, so the
    /// call reports its argument problems against that function. Nothing is chosen if the call
    /// could be one of an override with an error once that is corrected (see
    /// <see cref="FitsOfCorrectedOverride"/>). A tie that an erroneous
    /// argument or parameter type, or an unsupported parameter modifier, may cause is not
    /// broken by defaults; it fails as following from that error. The call is instead about
    /// an unusable method when one would accept the arguments, or when only unusable
    /// methods fit it by arity and names, or when the name has no candidate at all.
    /// </remarks>
    /// <param name="candidates">The candidates, and the .NET methods of the name that no program can use.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="boundArguments">The arguments bound with their own types.</param>
    /// <param name="valueTypes">The types of the values that each argument can give (see <see cref="ValueTypes"/>).</param>
    /// <param name="argumentConvertsTo">Gets whether an argument, by index, converts implicitly to a type.</param>
    /// <param name="hasNoTypeOfItsOwn">
    /// Gets whether an argument, by index, has no type of its own though it has no error either (see
    /// <see cref="HasNoTypeOfItsOwn(FlexibleValue)"/>).
    /// </param>
    private OverloadResolution ResolveOverload(
        Candidates candidates,
        SeparatedList<Argument> arguments,
        IReadOnlyList<BoundExpression> boundArguments,
        IReadOnlyList<IReadOnlyList<TypeSymbol>> valueTypes,
        Func<int, TypeSymbol, bool> argumentConvertsTo,
        Func<int, bool> hasNoTypeOfItsOwn)
    {
        var indices = Enumerable.Range(0, arguments.Count);

        bool IsErroneous(int argument) => boundArguments[argument].Type == TypeSymbol.Error && !hasNoTypeOfItsOwn(argument);

        // An argument without a value is reported as such, and a conditional without a type, bound with no overload chosen, as
        // having incompatible branches.
        bool IsReportedOnItsOwn(int argument)
            => boundArguments[argument].Type == TypeSymbol.Unit || hasNoTypeOfItsOwn(argument) && !EndsInImplicitMember(arguments[argument].Expression);

        // An argument marked with '&' fits only a 'ref' or 'out' parameter, and any other argument only the others.
        bool FitsMarker(ParameterSymbol parameter, int argument) => arguments[argument].Ampersand is not null == parameter.TakesVariable;

        bool FitsByMarker(Fit fit, int argument) => FitsMarker(fit.ParameterFor(argument), argument);

        // An erroneous argument fits all parameters alike.
        bool Takes(FunctionSymbol function, ParameterSymbol parameter, int argument)
        {
            if (!FitsMarker(parameter, argument))
                return IsErroneous(argument);

            return parameter.TakesVariable
                ? IsExactType(boundArguments[argument].Type, parameter.Type)
                : argumentConvertsTo(argument, ArgumentType(function, parameter));
        }

        bool Accepts(Fit fit, int argument) => Takes(fit.Function, fit.ParameterFor(argument), argument);

        bool AcceptsAll(Fit fit) => indices.All(argument => Accepts(fit, argument));

        // An erroneous argument has no known type, but its '&', or the absence of it, still says what it fits.
        bool AcceptsAllByMarker(Fit fit) => indices.All(argument => FitsByMarker(fit, argument) && Accepts(fit, argument));

        var (levels, unusable) = candidates;
        var names = ArgumentNames(arguments);
        List<List<Fit>> fittingByLevel =
        [
            .. levels.Select(level => level
                .SelectMany(function => FitsOf(function, names, candidates))
                .DistinctBy(static fit => (fit.Function, fit.NamedBy, fit.Defaults))
                .ToList()),
        ];

        // A .NET member that another hides is left out where that one fits (rule 4.17.6). They
        // have the same parameter types, so the arguments are tried against those of the hidden
        // one as the names and defaults of the other place them.
        FunctionSymbol? FittingHider(Fit fit) => fit.Function is MetadataFunction { Hiders: var hiders }
            ? hiders.FirstOrDefault(hider => FitsOf(hider, names, candidates).Exists(hiding => AcceptsAllByMarker(fit with { Mapping = hiding.Mapping })))
            : null;

        // The applicable candidates of the innermost level that has any.
        List<Fit>? InnermostApplicable(IEnumerable<List<Fit>> byLevel, Predicate<Fit> accepts)
        {
            var applicableByLevel = byLevel.Select(fits => fits.FindAll(fit => accepts(fit) && FittingHider(fit) is null));
            if (candidates.IsSuper)
                applicableByLevel = WithoutAbstractBesideDefault([.. applicableByLevel], candidates);
            return applicableByLevel
                .Select(applicable => WithoutExtended(applicable, candidates))
                .FirstOrDefault(static applicable => applicable.Count > 0);
        }

        // An override with an error that does not accept the call itself may do so once it is corrected.
        List<List<Fit>> correctedByLevel =
        [
            .. levels.Zip(fittingByLevel, (level, fits) => level
                .Where(function => HasOwnError(function) && !fits.Exists(fit => fit.Function == function && AcceptsAll(fit)))
                .SelectMany(broken => FitsOfCorrectedOverride(
                    broken, candidates, names, (inherited, parameter, argument) => IsReportedOnItsOwn(argument) || Takes(inherited, parameter, argument)))
                .ToList()),
        ];

        // Gets whether the call would be another one than 'chosen' if those overrides were corrected.
        bool MayMeanCorrected(FunctionSymbol? chosen)
            => correctedByLevel.Exists(corrected => corrected.Exists(AcceptsAll))
                && InnermostApplicable(fittingByLevel.Zip(correctedByLevel, static (fits, corrected) => (List<Fit>)[.. fits, .. corrected]), AcceptsAll) is { } applicable
                && ChooseMostSpecific(applicable, boundArguments, hasNoTypeOfItsOwn, candidates.IsSuper).Function != chosen;

        var innermostApplicable = InnermostApplicable(fittingByLevel, AcceptsAllByMarker);
        var ignoresMarkers = innermostApplicable is null && indices.Any(IsErroneous);
        if (ignoresMarkers)
            innermostApplicable = InnermostApplicable(fittingByLevel, AcceptsAll);
        if (innermostApplicable is { } applicable)
        {
            var chosen = ChooseMostSpecific(applicable, boundArguments, hasNoTypeOfItsOwn, candidates.IsSuper);

            // No valid argument with these markers fits any of the candidates, so none makes the call ambiguous between them.
            if (ignoresMarkers && chosen.Function is null)
                chosen = chosen with { FollowsFromErrors = true };
            if (MayMeanCorrected(chosen.Function))
                return OverloadResolution.OfBrokenOverride;

            // When only one candidate fits by arity and names, there is no choice.
            return chosen with
            {
                DependsOnUnknownTypes = fittingByLevel.Sum(static fits => fits.Count) > 1
                    && DependsOnUnknownTypes(applicable, chosen, valueTypes),
            };
        }

        if (correctedByLevel.Exists(corrected => corrected.Exists(AcceptsAll)))
            return OverloadResolution.OfBrokenOverride;

        List<Fit> fitting = [.. fittingByLevel.SelectMany(static fits => fits)];

        // Where only hidden members accept the arguments, the call is of a member that hides one,
        // and which is not a candidate: one that no program can use, or one of the other kind.
        var hider = fitting
            .Where(AcceptsAll)
            .Select(FittingHider)
            .FirstOrDefault(static hider => hider is not null);
        if (hider is not null)
            return new(null, [], Unusable: hider is MetadataFunction { Obstacle: not null } blocking ? blocking : null, Hider: hider);
        var unusableFitting = FittingByArityAndNames(unusable, names);
        var unusableAccepting = unusableFitting
            .Where(fit => indices.All(i => Accepts(fit, i) || IsArrayForParams(fit, i, boundArguments[i])))
            .ToList();
        if ((unusableAccepting.Count > 0 || fitting.Count > 0 ? unusableAccepting : unusableFitting) is { Count: > 0 } blocked)
        {
            return new(null, [], Unusable: LeastBlocked(blocked.Select(static fit => (MetadataFunction)fit.Function)),
                IsApplicable: unusableAccepting.Count > 0);
        }

        // Where no program can use anything of the name, that is why the call fails, whatever its arguments are.
        if (levels.IsEmpty && !unusable.IsEmpty)
            return new(null, [], Unusable: LeastBlocked(unusable), IsApplicable: false);

        if (levels is [[var only]])
            return OverloadResolution.Of(ClosestNaming(only, names, candidates)) with { IsApplicable = false };

        return fitting.Count == 1
            ? OverloadResolution.Of(fitting[0]) with { IsApplicable = false }
            : new(null, [], AreArgumentsReportedOnTheirOwnAllThatFail(
                [.. fitting, .. correctedByLevel.SelectMany(static corrected => corrected)], arguments.Count, Accepts, IsReportedOnItsOwn));
    }

    /// <summary>
    /// Gets whether <paramref name="function"/> has been reported for its parameters or for what it overrides, or is below such
    /// a one.
    /// </summary>
    private bool HasOwnError(FunctionSymbol function) => HasFailedParameterType(function) || _failedOverrides.Contains(function);

    /// <summary>
    /// Gets whether <paramref name="function"/> is an override with an error, and so is each method that it overrides, none of
    /// which overrides or implements one without. What it is meant for, and so its default values, may not be known.
    /// </summary>
    private bool IsOverrideOfNothing(FunctionSymbol function)
        => function is MethodSymbol { IsOverride: true, Implemented.IsEmpty: true } method
            && HasOwnError(method)
            && (method.Overridden is null || IsOverrideOfNothing(method.Overridden));

    /// <summary>
    /// Gets the ways in which arguments named <paramref name="names"/> fill the parameters of <paramref name="broken"/>, a
    /// candidate with an error, once that is corrected. It then has the parameter types and the default values of a method that
    /// it inherits, which the result has as its function, with parameter names of its own. If no such method is known, each of
    /// its parameters may have a default value.
    /// </summary>
    /// <param name="broken">The candidate with an error.</param>
    /// <param name="candidates">All candidates.</param>
    /// <param name="names">The names of the arguments (see <see cref="ArgumentNames"/>).</param>
    /// <param name="takes">Gets whether a parameter of a function takes an argument, by index.</param>
    private IEnumerable<Fit> FitsOfCorrectedOverride(
        FunctionSymbol broken, Candidates candidates, string?[] names, Func<FunctionSymbol, ParameterSymbol, int, bool> takes)
    {
        if (broken.ContainingType is not DeclaredTypeSymbol type)
            return [];

        FunctionSymbol[] others = [.. candidates.Levels.SelectMany(static level => level).Where(other => other != broken)];
        FunctionSymbol[] inherited = [.. others.Where(other => other.ContainingType is { } declaring && declaring != type && _core.IsSubtype(type, declaring))];

        // The other methods of the type, and those of the types below it.
        FunctionSymbol[] beside = [.. others.Except(inherited).Where(other => other.ContainingType is { } declaring && _core.IsSubtype(declaring, type))];
        if (inherited.Length > 0)
        {
            // The method is not meant for one that another of these overrides.
            return inherited
                .Where(meant => !Array.Exists(beside, other => AreSameMember(other, meant)))
                .SelectMany(meant => NamesIn(meant) is { } translated ? FitsOf(meant, translated, candidates) : []);
        }

        // Nor is it meant for one that is not known if another override is.
        var withDefaults = FitOf(broken, broken, names);
        return IsOverrideOfNothing(broken)
            && !Array.Exists(beside, other => other is MethodSymbol { IsOverride: true } && (!IsOverrideOfNothing(other) || AreSameMember(other, broken)))
            && withDefaults.Mapping.HasOnlyMissingArguments
                ? [withDefaults]
                : [];

        // Gets the names that the arguments have in the inherited method instead of those in the corrected one.
        string?[]? NamesIn(FunctionSymbol meant)
        {
            var (own, parameters) = (broken.Parameters, meant.Parameters);
            var mayGetOtherNames = own.Count < parameters.Count;
            int[] ordinals = [.. names.Select(name => own.FirstOrDefault(parameter => parameter.Name == name)?.Ordinal ?? -1)];
            if (names.Length > parameters.Count || names.Index().Any(argument => argument.Item is not null && ordinals[argument.Index] < 0 && !mayGetOtherNames))
                return null;

            // Where the types are right as far as they are known, only the unknown ones are corrected. Otherwise any parameter
            // may be moved, added or removed, so a named argument is one for each parameter that takes it.
            var hasRightTypes = own.Count == parameters.Count
                && own.Zip(parameters).All(static pair => pair.First.Type == TypeSymbol.Error || pair.First.Type == pair.Second.Type);
            if (!hasRightTypes)
                ordinals = PlaceByTypes(meant);
            return ordinals.Length == 0 && names.Length > 0
                ? null
                : [.. names.Select((name, i) => name is null ? null : parameters[ordinals[i]].Name)];
        }

        // Finds a parameter for each argument, so that those left have default values, or gives none if there is no such way.
        int[] PlaceByTypes(FunctionSymbol meant)
        {
            var parameters = meant.Parameters;
            var defaults = meant.DefaultsDeclarations.FirstOrDefault(meant).Parameters;
            var filledBy = new int[parameters.Count];
            Array.Fill(filledBy, -1);
            return Enumerable.Range(0, parameters.Count).All(argument => Place(argument, []))
                ? [.. names.Select((_, i) => Array.IndexOf(filledBy, i))]
                : [];

            // One that is already at a place that fits moves to another if it can. Those after the last argument stand for
            // the arguments that are left out.
            bool Place(int argument, HashSet<int> tried)
            {
                for (var place = 0; place < filledBy.Length; place++)
                {
                    if (!Fits(argument, place) || !tried.Add(place) || filledBy[place] >= 0 && !Place(filledBy[place], tried))
                        continue;

                    filledBy[place] = argument;
                    return true;
                }

                return false;
            }

            bool Fits(int argument, int place)
                => argument >= names.Length ? defaults[place] is { HasDefault: true } or { IsVararg: true }
                    : names[argument] is null ? argument == place
                    : takes(meant, parameters[place], argument);
        }
    }

    /// <summary>
    /// Gets the candidates on <c>super</c> that accept the arguments, by level, without the abstract methods of interfaces if
    /// a default is among them at any level (rule 5.5.9). On <c>super&lt;T&gt;</c>, the methods that the interface <c>T</c>
    /// declares are at another level than those that it inherits.
    /// </summary>
    private IEnumerable<List<Fit>> WithoutAbstractBesideDefault(List<List<Fit>> applicableByLevel, Candidates candidates)
    {
        return applicableByLevel.Exists(level => level.Exists(fit => IsOfInterface(fit, isAbstract: false)))
            ? applicableByLevel.Select(level => level.FindAll(fit => !IsOfInterface(fit, isAbstract: true)))
            : applicableByLevel;

        bool IsOfInterface(Fit fit, bool isAbstract) => InterfaceMethodsFor(fit.Function, candidates) is [var first, ..] && first.IsAbstract == isAbstract;
    }

    /// <summary>
    /// Gets those of <paramref name="applicable"/>, the candidates of one level that accept the arguments, that the call
    /// chooses among. A method of an interface is left out where one of an interface that extends it is there too, as a method
    /// of a base class is where one of a derived class fits. One that several interfaces declare with the same parameters is
    /// left out only where that is so for each of them (rule 4.17.6). Where the call can mean both kinds, a static method is also
    /// left out if one of an unrelated interface that is not static is there (rule 5.5.11).
    /// </summary>
    private List<Fit> WithoutExtended(List<Fit> applicable, Candidates candidates)
    {
        if (applicable.Count < 2)
            return applicable;

        var methods = applicable.ConvertAll(fit => InterfaceMethodsFor(fit.Function, candidates) is { Count: > 0 } several ? several : [fit.Function]);
        // An override in an interface is at the level of what it overrides, which can be in several interfaces.
        var declarations = methods.ConvertAll(static several => several
            .SelectMany(static method => method.CalledThrough is { IsEmpty: false } overridden ? overridden : [method])
            .ToList());

        // Those of the two kinds are never one method, so it matters which interfaces declare them, and not what they override.
        // Only the methods of objects that are not left out themselves come before a static one, so that one is always left.
        List<int> closest = [.. Enumerable.Range(0, applicable.Count).Where(i => !declarations[i].TrueForAll(IsExtended) && !IsExtendedByStatic(methods[i]))];
        return [.. closest.Where(i => !closest.Exists(other => ComesBeforeStatic(methods[other], applicable[i].Function))).Select(i => applicable[i])];

        bool IsExtended(FunctionSymbol declaration)
            => declarations.Exists(others => others.Exists(other => IsStatic(other) == IsStatic(declaration) && IsInExtending(other, declaration)));

        bool IsExtendedByStatic(List<FunctionSymbol> ofObjects)
            => applicable.Exists(other => IsStatic(other.Function)
                && other.Function.ContainingType is { IsInterface: true } type
                && ofObjects.TrueForAll(method => !IsStatic(method) && method.ContainingType is { } declaring && type.AllInterfaces.Contains(declaring)));

        static bool ComesBeforeStatic(List<FunctionSymbol> ofObjects, FunctionSymbol function)
            => IsStatic(function)
                && function.ContainingType is { IsInterface: true } type
                && ofObjects.TrueForAll(method => !IsStatic(method) && method.ContainingType is { IsInterface: true } declaring && declaring != type);

        static bool IsInExtending(FunctionSymbol function, FunctionSymbol other) => (function, other) switch
        {
            // An override in a .NET class is at the level of the base class, so only interfaces are compared.
            (MetadataFunction { DeclaringType.Kind: MetadataTypeKind.Interface } dotNet, MetadataFunction extended)
                => dotNet.IsInMoreDerivedTypeThan(extended),
            // Where the type of a parameter is not known, neither is whether the method fits the call.
            ({ ContainingType: InterfaceSymbol type }, { ContainingType: { IsInterface: true } extended })
                => type.AllInterfaces.Contains(extended) && !HasFailedParameterType(function),
            _ => false,
        };
    }

    /// <summary>
    /// Gets the interface methods that <paramref name="function"/>, one of <paramref name="candidates"/>, stands for: those of
    /// <see cref="Candidates.InterfaceMembers"/> with its parameters, or only itself if it is <c>private</c> or static, another hides it,
    /// or it is not among them.
    /// On <c>super</c> they are either all abstract or all defaults, which come before the abstract ones. There are none for a
    /// function that is not one of an interface.
    /// </summary>
    private List<FunctionSymbol> InterfaceMethodsFor(FunctionSymbol function, Candidates candidates)
    {
        if (function.ContainingType is not { IsInterface: true })
            return [];

        List<FunctionSymbol> methods = function.Visibility == Visibility.Private || IsStatic(function) || function is MetadataFunction { Hiders.IsEmpty: false }
            ? []
            : [.. candidates.InterfaceMembers.Where(member => AreOneMethod(member, function))];
        if (candidates.IsSuper && methods.Exists(static member => !member.IsAbstract))
            methods.RemoveAll(static member => member.IsAbstract);
        return methods.Count > 0 ? methods : [function];
    }

    /// <summary>
    /// Chooses among <paramref name="applicable"/>, the candidates of one level that accept the arguments (see
    /// <see cref="ResolveOverload"/>).
    /// </summary>
    private OverloadResolution ChooseMostSpecific(
        List<Fit> applicable, IReadOnlyList<BoundExpression> boundArguments, Func<int, bool> hasNoTypeOfItsOwn, bool isSuper)
    {
        // The candidates no other is more specific than: the one the call refers to, or
        // those it is ambiguous between.
        var best = applicable.Where(fit => !applicable.Any(other => IsMoreSpecific(other, fit, boundArguments, hasNoTypeOfItsOwn))).ToList();
        if (best.Count == 1)
            return OverloadResolution.Of(best[0]);

        // A tie an earlier error may cause is left unbroken: fixing that error could make
        // any of the tied candidates, with or without defaults, the right one.
        if (IsAmbiguityFromErrors(best, boundArguments, hasNoTypeOfItsOwn))
            return new(null, [.. best.Select(static fit => fit.Function)], FollowsFromErrors: true);

        // On a tie, the candidates that fill no parameter from a default win.
        if (best.Where(static fit => !fit.FillsFromADefault).ToList() is { Count: > 0 } withoutDefaults)
            best = withoutDefaults;

        // Of those left, one that takes a value wins over one that takes a reference to a variable (rule 10.4.2).
        best = best.FindAll(fit => !best.Exists(other => TakesMoreByValue(other, fit, boundArguments.Count)));

        if (best.Count == 1)
            return OverloadResolution.Of(best[0]);

        // Declarations of one method are separate candidates where the type of none fits all the others. The names can leave
        // some whose types do fit, unless those of one put the arguments in other places than those of another (rule 4.17.6).
        if (!best[0].FillsFromADefault
            && best.TrueForAll(fit => fit.HasSamePlacesAs(best[0]))
            && FindOneForAll([.. best.Select(static fit => fit.Function)], isSuper) is { } one)
        {
            return OverloadResolution.Of(best.Find(fit => fit.Function == one));
        }

        // A call that fits one method by the names or default values of several declarations is ambiguous between these.
        ImmutableArray<FunctionSymbol> functions = DeclarationsBy(static fit => fit.Function);
        if (best[0].FillsFromADefault && DeclarationsBy(static fit => fit.DefaultsFrom) is { Length: > 1 } withDefaults && AreOfSeveralInterfaces(withDefaults))
            return new(null, withDefaults, NamedBy: best[0].NamedBy, HasSeveralDefaults: true);
        if (functions.Length == 1)
            functions = DeclarationsBy(static fit => fit.NamedBy);
        return new(null, functions, NamedBy: best[0].NamedBy);

        ImmutableArray<FunctionSymbol> DeclarationsBy(Func<Fit, FunctionSymbol> declaration) => [.. best.Select(declaration).Distinct()];
    }

    /// <summary>
    /// Gets whether the choice among <paramref name="applicable"/> relies on supertypes of a class, struct or
    /// interface that have been reported and are not known: one of them takes a value as such a supertype, and
    /// the one that <paramref name="chosen"/> refers to does not take the value's own type.
    /// </summary>
    /// <param name="applicable">The candidates of one level that accept the arguments.</param>
    /// <param name="chosen">The one that was chosen, if the call is not ambiguous.</param>
    /// <param name="valueTypes">The types of the values that each argument can give (see <see cref="ValueTypes"/>).</param>
    private bool DependsOnUnknownTypes(List<Fit> applicable, OverloadResolution chosen, IReadOnlyList<IReadOnlyList<TypeSymbol>> valueTypes)
    {
        var chosenFit = applicable.Where(fit => fit.Function == chosen.Function && fit.NamedBy == chosen.NamedBy).Cast<Fit?>().FirstOrDefault();
        return valueTypes.Index().Any(argument => argument.Item.Any(type =>
            chosenFit?.ParameterTypeFor(argument.Index) != type
                && applicable.Exists(fit => MayDeriveFrom(type, fit.ParameterTypeFor(argument.Index)))));
    }

    /// <summary>
    /// Gets the types of the values that <paramref name="value"/> can give: those of the branches of a conditional,
    /// or otherwise its own.
    /// </summary>
    private static IEnumerable<TypeSymbol> ValueTypes(FlexibleValue value) => value switch
    {
        FlexibleBlock { Value: { } blockValue } => ValueTypes(blockValue),
        FlexibleIf { Else: not null } or FlexibleWhen => Branches(value).SelectMany(ValueTypes),
        _ => [value.Type],
    };

    /// <summary>
    /// Gets the functions whose parameters arguments named <paramref name="names"/> fill, by
    /// arity and names alone.
    /// </summary>
    private static List<Fit> FittingByArityAndNames<TFunction>(ImmutableArray<TFunction> functions, string?[] names)
        where TFunction : FunctionSymbol
        => [.. functions
            .Select(function => FitOf(function, function, names))
            .Where(static fit => fit.Mapping.Succeeded)];

    /// <summary>
    /// Gets the ways in which arguments named <paramref name="names"/> fill the parameters of the method that
    /// <paramref name="function"/>, one of <paramref name="candidates"/>, declares, by arity and names alone. Where several
    /// interfaces declare it (see <see cref="SameMethodDeclarations"/>), this is where the declaration that the call is one of is
    /// chosen, so the result is the same for each candidate among them (rule 4.17.6). It is the first of those whose type fits
    /// all the others that accepts the call with its own names and default values. If there is none, another declaration gives
    /// the names or the default values. There are several ways only where the declarations have the same names in different
    /// places, or different default values that the call uses.
    /// </summary>
    private List<Fit> FitsOf(FunctionSymbol function, string?[] names, Candidates candidates)
    {
        var declarations = SameMethodDeclarations(function, candidates);
        if (declarations.Count == 1)
        {
            var only = FitOf(function, function, names, candidates.FindInheritedDefaults(function));
            return only.Mapping.Succeeded ? [only] : [];
        }

        var callable = declarations.FindAll(declaration
            => declaration is not MetadataFunction { Obstacle: not null } && FitsAll(declaration, declarations));
        if (callable.Count == 0)
            callable.Add(function);

        List<Fit> fits = [];
        foreach (var declaration in callable)
            Add(declaration, declaration);

        var withDefaults = declarations.FindAll(declaration => HasDefaults(declaration) && IsCandidate(declaration, candidates));
        foreach (var namedBy in declarations.OrderByDescending(callable.Contains))
        {
            foreach (var defaults in HasDefaults(namedBy) ? [namedBy] : withDefaults.Prepend(namedBy))
                Add(namedBy, defaults);
        }

        return fits;

        static bool HasDefaults(FunctionSymbol declaration) => declaration.DefaultsDeclarations.Any();

        void Add(FunctionSymbol namedBy, FunctionSymbol defaults)
        {
            var fit = FitOf(namedBy, namedBy, names, defaults);
            if (!fit.Mapping.Succeeded)
                return;

            // The declaration that has the default values, or else the names, is called itself if its type allows it.
            var preferred = fit.FillsFromADefault && callable.FindAll(HasTheDefaults) is { Count: > 0 } having ? having : callable;
            var called = preferred.Contains(namedBy) ? namedBy : preferred[0];
            fit = fit with
            {
                Function = called,
                Defaults = fit.FillsFromADefault && !HasTheDefaults(called) ? defaults.DefaultsDeclarations.First() : null,
            };
            if (!fits.Exists(other => other.HasSamePlacesAs(fit) && !(fit.FillsFromADefault && HaveOtherDefaults(other.DefaultsFrom, fit.DefaultsFrom))))
                fits.Add(fit);

            bool HasTheDefaults(FunctionSymbol declaration) => !HaveOtherDefaults(declaration, defaults);
        }
    }

    /// <summary>
    /// Gets how arguments named <paramref name="names"/> fill the parameters of <paramref name="function"/> by the names of
    /// <paramref name="namedBy"/>, with the default values of <paramref name="defaults"/>, or its own.
    /// </summary>
    private static Fit FitOf(FunctionSymbol function, FunctionSymbol namedBy, string?[] names, FunctionSymbol? defaults = null)
        => new(function, ArgumentMapping.Map(namedBy.Parameters, names, (defaults ?? function).Parameters), namedBy, defaults);

    /// <summary>
    /// Gets the declarations that several interfaces have for the method that <paramref name="function"/>, one of
    /// <paramref name="candidates"/>, declares, in the order in which the interfaces are listed, or only the function itself if
    /// there are no others (rule 4.17.6). A call on <c>super</c> uses only the function, and so does one of declarations that
    /// are separate candidates because the type of none fits all: the names can then say which one is meant. A member that hides
    /// a method and is no candidate, because it is static or no program can use it, is not one of the declarations.
    /// </summary>
    private List<FunctionSymbol> SameMethodDeclarations(FunctionSymbol function, Candidates candidates)
        => !candidates.IsSuper
            && InterfaceMethodsFor(function, candidates) is { Count: > 1 } all
            && all.Contains(function)
            && !(FindMostSpecific(all) is null && all.Exists(other => other != function && IsCandidate(other, candidates)))
                ? all
                : [function];

    private static bool IsCandidate(FunctionSymbol function, Candidates candidates) => candidates.Levels.Any(level => level.Contains(function));

    /// <summary>
    /// Gets how arguments named <paramref name="names"/> fill the parameters of <paramref name="function"/>, the only
    /// candidate, by the names of the declaration that most of them fit.
    /// </summary>
    private Fit ClosestNaming(FunctionSymbol function, string?[] names, Candidates candidates)
        => SameMethodDeclarations(function, candidates)
            .OrderByDescending(declaration => declaration == function)
            .Select(declaration => FitOf(function, declaration, names, candidates.FindInheritedDefaults(function)))
            .MinBy(static fit => fit.Mapping.Errors.Length);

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
    /// argument.
    /// </summary>
    private static bool AreArgumentsReportedOnTheirOwnAllThatFail(
        List<Fit> fitting,
        int argumentCount,
        Func<Fit, int, bool> accepts,
        Func<int, bool> isReportedOnItsOwn)
    {
        var indices = Enumerable.Range(0, argumentCount);
        return indices.Any(isReportedOnItsOwn)
            && fitting.Any(fit => indices.All(i => isReportedOnItsOwn(i) || accepts(fit, i)));
    }

    /// <summary>
    /// Gets whether an ambiguity between <paramref name="tied"/> may follow from an error
    /// already reported: at some argument, the argument or a tied candidate's parameter
    /// type failed to bind, and the tied candidates' parameter types there may differ.
    /// Fixing that error could then make the argument match one of them exactly. An
    /// argument without a type of its own is not an error: it fits each tied candidate.
    /// A tie between candidates whose <c>vararg</c> parameters differ also counts as
    /// following from an error: that modifier is reported as not yet supported, and could
    /// decide the call.
    /// </summary>
    private static bool IsAmbiguityFromErrors(List<Fit> tied, IReadOnlyList<BoundExpression> arguments, Func<int, bool> hasNoTypeOfItsOwn)
        => tied.Skip(1).Any(fit => !HaveSameVarargParameters(tied[0].Function, fit.Function))
        || Enumerable.Range(0, arguments.Count).Any(i =>
            ((arguments[i].Type == TypeSymbol.Error && !hasNoTypeOfItsOwn(i)) || tied.Any(fit => fit.ParameterTypeFor(i) == TypeSymbol.Error))
            && tied.Any(first => tied.Any(second => MayHaveDifferentParameterTypes(first, second, i))));

    /// <summary>
    /// Gets whether two functions have the same <c>vararg</c> parameters: the same types at the
    /// same positions.
    /// </summary>
    private static bool HaveSameVarargParameters(FunctionSymbol first, FunctionSymbol second)
    {
        static IEnumerable<(int, TypeSymbol)> Varargs(FunctionSymbol function)
            => function.Parameters
                .Where(static parameter => parameter.IsVararg)
                .Select(static parameter => (parameter.Ordinal, parameter.Type));

        return Varargs(first).SequenceEqual(Varargs(second));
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
    /// Gets whether <paramref name="first"/> is more specific than <paramref name="second"/>
    /// for these arguments, parameter by parameter (rule 4.17.2). No argument may fit its
    /// parameter in <paramref name="second"/> better than in <paramref name="first"/>, and at
    /// least one must fit better in <paramref name="first"/>.
    /// </summary>
    /// <param name="first">The candidate that may be more specific.</param>
    /// <param name="second">The candidate it is compared with.</param>
    /// <param name="arguments">The arguments bound with their own types.</param>
    /// <param name="hasNoTypeOfItsOwn">Gets whether an argument, by index, has no type of its own though it has no error either.</param>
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
    /// Gets whether <paramref name="first"/> takes by value some of the <paramref name="argumentCount"/> arguments that
    /// <paramref name="second"/> takes through an <c>in</c> or <c>ref readonly</c> parameter, and the reverse is so for none
    /// (rule 10.4.2).
    /// </summary>
    private static bool TakesMoreByValue(Fit first, Fit second, int argumentCount)
    {
        var arguments = Enumerable.Range(0, argumentCount);
        return arguments.Any(i => TakesOnlyFirstByValue(first, second, i)) && !arguments.Any(i => TakesOnlyFirstByValue(second, first, i));

        static bool TakesOnlyFirstByValue(Fit first, Fit second, int argument)
            => first.ParameterFor(argument).ReferenceKind == ReferenceKind.None && second.ParameterFor(argument).IsIn;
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
    /// The type of the argument, or <see langword="null"/> for one without a type of its
    /// own (see <see cref="HasNoTypeOfItsOwn(FlexibleValue)"/>). It matches no parameter exactly.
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
    /// Gets whether a call with <paramref name="arguments"/> that is ambiguous, as <paramref name="resolution"/> says, may be so only
    /// because of a member with an error (see <see cref="MayMeanMemberWithError"/>). An override has the default values of what it
    /// overrides, so one that is meant for a single method leaves a call ambiguous that needs them. Only a call that names an
    /// argument may not fit the names of the override, and on <c>super</c> the override may have no body.
    /// </summary>
    private bool MayBeAmbiguousBecauseOfError(OverloadResolution resolution, SeparatedList<Argument> arguments, Candidates candidates, Scope scope)
        => resolution.Best.Length > 1
            && AreOfSeveralInterfaces(resolution.Best)
            && candidates.CalledOn is { } calledOn
            && InheritingTypeOf(calledOn) is DeclaredTypeSymbol type
            && (resolution.HasSeveralDefaults && !candidates.IsSuper && arguments.All(static argument => argument.Name is null)
                ? MayHaveOneOfDefaults(type, resolution.Best)
                : MayMeanMemberWithError(type, resolution.Best, candidates.IsSuper, scope));

    /// <summary>
    /// Reports a call that no overload accepts, with a note at every candidate, or one
    /// ambiguous between several equally specific overloads, with a note at each of them.
    /// </summary>
    /// <param name="name">Where the call names the function.</param>
    /// <param name="candidates">Every candidate, of which there is at least one.</param>
    /// <param name="best">The candidates the call is ambiguous between, or none if none accepts it.</param>
    private void ReportOverloadResolutionFailure(TextSpan name, Candidates candidates, ImmutableArray<FunctionSymbol> best)
    {
        // Overloads share a name, but .NET ones that are inherited have different types.
        ImmutableArray<FunctionSymbol> all = [.. candidates.Levels.SelectMany(static level => level)];
        var displayName = all[0].DisplayName;
        if (best.IsEmpty)
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, name, CandidateNotes(all, name), displayName);
        else if (AreOfSeveralInterfaces(best))
        {
            if (candidates.IsSuper)
                ReportAmbiguousSuper(best[0].Name, best, name);
            else
            {
                // The type of one of them can fit that of another, but not that of a third.
                var (first, second) = best
                    .SelectMany(one => best.Select(other => (First: one, Second: other)))
                    .FirstOrDefault(pair => HaveAmbiguousTypes(pair.First, pair.Second), (First: best[0], Second: best[1]));
                ReportAmbiguousMember(first, second, name);
            }
        }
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
            candidate.DeclaredAt ?? name,
            $"Candidate: {(candidate.CallKind == CallKind.Intrinsic ? "built-in " : "")}{SignatureWithNames(candidate, typeNames)}"))];
    }

    private static TextSpan DeclarationSpan(FunctionSymbol function) => function.DeclaredAt ?? default;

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
        => function switch
        {
            MetadataFunction dotNet => dotNet.NameWith(typeNames.Of(dotNet.DeclaringType.SilkType)),
            ConstructorSymbol constructor => typeNames.Of(constructor.DeclaringType),
            MethodSymbol method => $"{typeNames.Of(method.DeclaringType)}.{method.Name}",
            _ => function.DisplayName,
        };

    /// <summary>Renders <c>F(Int, vararg String)</c>.</summary>
    private static string SignatureWithTypes(FunctionSymbol function)
    {
        var typeNames = new TypeNames(TypesIn(function));
        return NameOf(function, typeNames) + ParameterTypes(function, typeNames);
    }

    /// <summary>
    /// Renders <c>F(Int, vararg String)</c>, without the type that declares <paramref name="member"/>. One of a generic
    /// .NET method, which overrides only another generic one, is <c>F&lt;T&gt;(Int, vararg String)</c>.
    /// </summary>
    private static string SignatureInItsType(FunctionSymbol member)
    {
        var typeParameters = member is MetadataMethod { Arity: > 0 } generic ? $"<{string.Join(", ", generic.TypeParameterNames)}>" : "";
        return $"{member.Name}{typeParameters}{ParameterTypes(member, new TypeNames(TypesIn(member)))}";
    }

    private static string ParameterTypes(FunctionSymbol function, TypeNames typeNames)
        => $"({string.Join(", ", function.Parameters.Select(p => $"{VarargPrefix(p)}{ReferencePrefix(p)}{typeNames.Of(p.Type)}"))})";

    /// <summary>
    /// Gets the types that the signature of <paramref name="function"/> shows: those of its
    /// parameters, and the one that declares it.
    /// </summary>
    private static IEnumerable<TypeSymbol> TypesIn(FunctionSymbol function)
        => function.Parameters.Select(static parameter => parameter.Type).Concat(DeclaringTypeOf(function));

    /// <summary>
    /// Gets the type that declares <paramref name="function"/>, or none for a top-level or built-in function.
    /// </summary>
    private static IEnumerable<TypeSymbol> DeclaringTypeOf(FunctionSymbol function) => function switch
    {
        MetadataFunction dotNet => [dotNet.DeclaringType.SilkType],
        ConstructorSymbol constructor => [constructor.DeclaringType],
        MethodSymbol method => [method.DeclaringType],
        _ => [],
    };

    private static string VarargPrefix(ParameterSymbol parameter) => parameter.IsVararg ? "vararg " : "";

    private static string ReferencePrefix(ParameterSymbol parameter) => parameter.ReferenceKind switch
    {
        ReferenceKind.None => "",
        ReferenceKind.Ref => "ref ",
        ReferenceKind.Out => "out ",
        ReferenceKind.In => "in ",
        _ => throw new UnreachableException($"Unexpected kind of reference '{parameter.ReferenceKind}'."),
    };

    /// <summary>
    /// The functions a name refers to at one lookup level.
    /// </summary>
    private readonly record struct FunctionLevel(LookupPosition Level, IEnumerable<FunctionSymbol> Functions);

    /// <summary>
    /// The functions, methods or constructors a call may refer to, or the indexers a subscript may.
    /// </summary>
    /// <param name="Levels">Those that can be used, by lookup level, innermost first, without empty levels.</param>
    /// <param name="Unusable">The .NET methods or indexers of the name that no program can use, which are not candidates.</param>
    private readonly record struct Candidates(ImmutableArray<ImmutableArray<FunctionSymbol>> Levels, ImmutableArray<MetadataFunction> Unusable)
    {
        /// <summary>
        /// Gets the type of the name when it is ambiguous, or when its import or declaration failed. The
        /// call is then one of a function only if a function accepts it, and constructors are
        /// candidates only to tell that. It is <see langword="null"/> for any other name.
        /// </summary>
        public TypeLookup? UnresolvedType { get; init; }

        /// <summary>
        /// Gets whether the name may also be that of a method that a class inherits and that is not known,
        /// because it or the type that has it has been reported. That no candidate fits is then not
        /// reported. The same goes for a struct, which inherits the default members of its interfaces.
        /// </summary>
        public bool MayMissInherited { get; init; }

        /// <summary>
        /// Gets whether the type of the name may have constructors that the parser abandoned. That no
        /// candidate fits is then not reported either.
        /// </summary>
        public bool MayMissConstructors { get; init; }

        /// <summary>Gets whether they are the methods that a call on <c>super</c> can mean.</summary>
        public bool IsSuper { get; init; }

        /// <summary>
        /// Gets those that have the default values of an interface method, which they implement only in the class that the call
        /// is made on, each with that method (rule 4.9.3). It is <see langword="null"/> if there are none.
        /// </summary>
        public IReadOnlyDictionary<FunctionSymbol, FunctionSymbol>? InheritedDefaults { get; init; }

        /// <summary>
        /// Gets the type that the call is made on, whose interfaces the <see cref="InheritedDefaults"/> are from.
        /// </summary>
        public NamedType? CalledOn { get; init; }

        /// <summary>
        /// Finds the method in <see cref="InheritedDefaults"/> whose default values <paramref name="function"/>, one of the
        /// candidates, has. One that stands for an override which no program can use has those of the override.
        /// </summary>
        public FunctionSymbol? FindInheritedDefaults(FunctionSymbol function)
            => InheritedDefaults?.GetValueOrDefault((function as MetadataFunction)?.NamedBy ?? function);

        /// <summary>
        /// Gets the methods of the name that a type of the program has from its interfaces, without the <c>private</c> ones, or
        /// those of a .NET interface and the ones that it extends, without those that another hides. A candidate can stand for
        /// several of them (see <see cref="InterfaceMethodsOf"/> and <see cref="WithOneForSeveralInterfaces"/>).
        /// </summary>
        public ImmutableArray<FunctionSymbol> InterfaceMembers { get; init; } = [];
    }

    /// <summary>
    /// The outcome of choosing among the overloads of a name.
    /// </summary>
    /// <param name="Function">The overload the call refers to, or <see langword="null"/> when none or several fit.</param>
    /// <param name="Best">
    /// When an overload is selected, just that overload; otherwise the candidates the call
    /// is ambiguous between (the applicable candidates no other is more specific than,
    /// narrowed to those filling no parameter from a default when there are any, and then to
    /// those that take arguments by value), or none when no candidate is applicable.
    /// </param>
    /// <param name="FollowsFromErrors">
    /// Whether the call fails only as a consequence of errors reported on their own: an
    /// ambiguity left by an erroneous argument or parameter type, or by an unsupported
    /// parameter modifier (decided before the tie is broken by defaults, so such a tie is
    /// never broken), no overload fitting only because of arguments without a value or
    /// conditional arguments without a type of their own, or a call that may be one of an override
    /// with an error (see <paramref name="MayMeanBrokenOverride"/>). The failure is then not reported.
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
    /// Whether the selected overload, or <paramref name="Unusable"/>, accepts the arguments. An overload that does
    /// not is selected only so that the call reports its argument problems against it.
    /// </param>
    /// <param name="DependsOnUnknownTypes">
    /// Whether the choice relies on supertypes that have been reported and are not known. Nothing more is then
    /// reported about the call.
    /// </param>
    /// <param name="NamedBy">
    /// The declaration whose parameter names the arguments use, or <see langword="null"/> if it is <paramref name="Function"/>.
    /// It is another one where several interfaces declare the method (rule 4.17.6).
    /// </param>
    /// <param name="Defaults"><inheritdoc cref="Fit" path="/param[@name='Defaults']"/></param>
    /// <param name="HasSeveralDefaults">
    /// Whether the call is ambiguous because it omits an argument for which <paramref name="Best"/>, declarations of one method in
    /// several interfaces, have different default values.
    /// </param>
    /// <param name="MayMeanBrokenOverride">
    /// Whether nothing is selected because the call may be one of an override with an error once that is corrected.
    /// </param>
    private readonly record struct OverloadResolution(
        FunctionSymbol? Function,
        ImmutableArray<FunctionSymbol> Best,
        bool FollowsFromErrors = false,
        MetadataFunction? Unusable = null,
        FunctionSymbol? Hider = null,
        bool IsApplicable = true,
        bool DependsOnUnknownTypes = false,
        FunctionSymbol? NamedBy = null,
        FunctionSymbol? Defaults = null,
        bool HasSeveralDefaults = false,
        bool MayMeanBrokenOverride = false)
    {
        /// <summary>Gets the outcome for a call that may be one of an override with an error once that is corrected.</summary>
        public static OverloadResolution OfBrokenOverride { get; } = new(null, [], FollowsFromErrors: true, MayMeanBrokenOverride: true);

        /// <summary>Gets the choice of <paramref name="fit"/>.</summary>
        public static OverloadResolution Of(Fit fit) => new(fit.Function, [fit.Function], NamedBy: fit.NamedBy, Defaults: fit.Defaults);
    }

    /// <summary>
    /// A trial binding of a call argument, against a type or with its own.
    /// </summary>
    /// <param name="Value">The argument before it settles, whose branches, for a conditional, can each be tested against a type.</param>
    /// <param name="Bound">The argument settled on its type.</param>
    private readonly record struct ArgumentTrial(FlexibleValue Value, BoundExpression Bound);

    /// <summary>
    /// A candidate whose parameters a call's arguments fill, with the way they fill them.
    /// </summary>
    /// <param name="Function">The candidate.</param>
    /// <param name="Mapping">The way the arguments fill its parameters.</param>
    /// <param name="NamedBy">The declaration whose parameter names the arguments use (see <see cref="SameMethodDeclarations"/>).</param>
    /// <param name="Defaults">
    /// The declaration whose default values omitted arguments have, or <see langword="null"/> if they are those that
    /// <paramref name="Function"/> has itself (rule 4.9.3).
    /// </param>
    private readonly record struct Fit(FunctionSymbol Function, ArgumentMapping Mapping, FunctionSymbol NamedBy, FunctionSymbol? Defaults)
    {
        /// <summary>Gets the declaration whose default values omitted arguments have.</summary>
        public FunctionSymbol DefaultsFrom => Defaults ?? Function;

        /// <summary>Gets whether every argument fills the same parameter as in <paramref name="other"/>.</summary>
        public bool HasSamePlacesAs(Fit other) => Mapping.ParameterForArgument.SequenceEqual(other.Mapping.ParameterForArgument);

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
    }
}
