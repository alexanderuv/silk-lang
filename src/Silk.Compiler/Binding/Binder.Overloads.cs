using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// Overloads: several top-level functions, or .NET methods of a type, under one name, and
/// the choice among them at a call.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether the declaration of <paramref name="function"/> has been reported for its parameters or because it has the
    /// signature of another one, or will be for its missing <c>override</c>. Which calls it is meant to accept is then not known.
    /// A .NET function is not declared in the program, so it has no such error. A method that has failed already is no candidate
    /// (see <see cref="UnknownMembers.MayMeanFailed(DeclaredTypeSymbol, string)"/>).
    /// </summary>
    private bool HasErrorInDeclaration(FunctionSymbol function)
        => function is not MetadataFunction
            && (function.HasFailedParameters
                || _declarations.IsDuplicate(function)
                || _inherited.WillBeReportedWithoutOverride(function));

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
            var own = FunctionsOf(_types.MembersOf(type)).ToLookup(type.IsMethodOfAny);
            levels.Add(new(new(LookupLevel.Member), own[false].Where(static method => !MembersOfTypes.IsAtLevelOfOverridden(method))));

            // The first level is that of the type itself, and the last that of `Any`, whose methods are those
            // that the scope has, unless a .NET class has them already.
            var inherited = _members.MethodsOf(NamedTypeOf(type), name, isStatic: false, context.Scope);
            for (var i = 1; i < inherited.Count - 1; i++)
                levels.Add(new(new(LookupLevel.Inherited, i), inherited[i]));
            if (type is not ClassSymbol { DotNetBaseClass: not null })
                levels.Add(new(new(LookupLevel.Inherited, inherited.Count), own[true].Any() ? inherited[^1] : []));
        }

        levels.Add(new(new(LookupLevel.Program), FunctionsOf(_topLevelScope)));
        levels.Add(new(new(LookupLevel.BuiltIn), FunctionsOf(_topLevelScope.BuiltIns)));
        return levels.FindAll(static level => level.Functions.Any());

        IEnumerable<FunctionSymbol> FunctionsOf(Scope scope) => scope.LookupLocalValueCandidates(name).OfType<FunctionSymbol>();
    }

    /// <summary>
    /// Binds the arguments of a call, in source order, and chooses the overload that it refers to. A flexible argument is bound
    /// against the type of the parameter that it fills, so the choice comes first and uses trials.
    /// </summary>
    private (List<BoundExpression> Arguments, OverloadResolution Resolution) BindArgumentsAndResolveOverload(
        SeparatedList<Argument> arguments,
        Candidates candidates,
        BindingContext context)
    {
        if (!arguments.Any(IsFlexible))
        {
            List<BoundExpression> boundFirst = BindInOrder(arguments, context, (argument, _, afterOthers) => BindArgument(argument, ExpressionUse.Value, afterOthers));
            return (boundFirst, UnlessUnknown(ResolveOnEachType(candidates, [.. arguments.Zip(boundFirst, SettledArgument)]), candidates));
        }

        var names = ArgumentNames(arguments);

        // If the call can mean nothing else, a single candidate is chosen whatever the arguments are.
        var resolution = candidates is { Levels: [[var only]], Unusable.IsEmpty: true, UnresolvedType: null, MayMissInherited: false, MayMissConstructors: false, OnOtherTypes.Count: 0 }
            && only is not MetadataFunction { Hiders.IsEmpty: false }
            && (names.All(static name => name is null) || SameMethodDeclarations(only, candidates).Count == 1)
            ? new OverloadResolution.Chosen(ClosestNaming(only, names, candidates), AcceptsArguments: false)
            : ResolveOverloadByTrials(arguments, candidates, context);
        resolution = UnlessUnknown(resolution, candidates);

        // A member that is no candidate, but is why the call fails, still says what the arguments are for, if it accepts them.
        ImmutableArray<Fit> meant = resolution switch
        {
            OverloadResolution.Chosen { Fit: var fit } => [fit],
            OverloadResolution.Ambiguous { Tied: [var first, ..] } => [first],
            OverloadResolution.Blocked { By: var member, AcceptsArguments: true } => [FitOf(member, member, names)],
            OverloadResolution.Unknown { Possible: var possible } => possible,
            OverloadResolution.NoneFits or OverloadResolution.OfUnresolvedType or OverloadResolution.Blocked => [],
            _ => throw new UnreachableException(),
        };
        ExpressionUse[] uses = resolution is OverloadResolution.NoneFits
            ? [.. names.Select(static _ => ExpressionUse.Misplaced)]
            : [.. names.Select((_, i) => UseOfArgument(i, meant))];
        var hasNoTypeForImplicitMembers = resolution is OverloadResolution.Ambiguous or OverloadResolution.Blocked { AcceptsArguments: true };
        List<BoundExpression> bound = BindInOrder(arguments, context, (argument, i, afterOthers) =>
            BindArgument(argument, hasNoTypeForImplicitMembers && EndsInImplicitMember(argument.Expression) ? ExpressionUse.Misplaced : uses[i], afterOthers));
        return (bound, resolution);
    }

    /// <summary>
    /// Gets <paramref name="resolution"/>, the choice among <paramref name="candidates"/>, unless the call may instead mean a type or a
    /// function that is not known because its declaration, import or supertype has been reported.
    /// </summary>
    private OverloadResolution UnlessUnknown(OverloadResolution resolution, Candidates candidates)
    {
        // Constructors are candidates of an unresolved type only to tell that no function accepts the call.
        if (candidates.UnresolvedType is { } type
            && (resolution.Accepting is [var accepting, ..]
                ? accepting.Function.IsConstructor
                : type.IsErroneous || resolution is not OverloadResolution.NoneFits { IsReportedAtArguments: true }))
        {
            return new OverloadResolution.OfUnresolvedType(type);
        }

        // Functions that a call is ambiguous between are further in than a constructor, unless they include one.
        var mayMeanUnknown = candidates.MayMissInherited
            || candidates.MayMissConstructors && (resolution is not OverloadResolution.Ambiguous { Between: var between } || between.Any(static function => function.IsConstructor));
        var isUnknown = resolution switch
        {
            OverloadResolution.Chosen { Fit.Function: var function, AcceptsArguments: var accepts }
                => !accepts && mayMeanUnknown || candidates.CalledOn is { } calledOn && _unknownMembers.MayCallInsteadOf(function, calledOn),
            _ => mayMeanUnknown,
        };
        return isUnknown ? new OverloadResolution.Unknown([]) : resolution;
    }

    /// <summary>
    /// Chooses among <paramref name="candidates"/>. If none accepts <paramref name="arguments"/>, tries those of each of
    /// <see cref="Candidates.OnOtherTypes"/> in turn.
    /// </summary>
    private OverloadResolution ResolveOnEachType(Candidates candidates, IReadOnlyList<CallArgument> arguments)
    {
        var resolution = ResolveOverload(candidates, arguments);
        if (!resolution.Accepting.IsEmpty)
            return resolution;

        foreach (var other in candidates.OnOtherTypes)
        {
            if (ResolveOverload(other.Candidates, arguments) is { Accepting.IsEmpty: false } onOther)
                return onOther with { On = other };
        }

        return resolution;
    }

    /// <summary>
    /// Binds each of <paramref name="arguments"/>, whose first one is in <paramref name="context"/>, with <paramref name="bind"/>,
    /// which gets its position and its context: what the arguments before it prove holds in it.
    /// </summary>
    private List<T> BindInOrder<T>(SeparatedList<Argument> arguments, BindingContext context, Func<Argument, int, BindingContext, T> bind)
    {
        List<T> bound = new(arguments.Count);
        foreach (var argument in arguments)
        {
            bound.Add(bind(argument, bound.Count, context));
            context = After(argument, context);
        }

        return bound;
    }

    /// <summary>
    /// Chooses among <paramref name="candidates"/> by trial bindings of the arguments. An operand of a <c>??</c> becomes text only
    /// if no candidate accepts the arguments otherwise: <c>n ?? "x"</c> is for <c>F(Any)</c> rather than <c>F(String)</c>.
    /// </summary>
    private OverloadResolution ResolveOverloadByTrials(SeparatedList<Argument> arguments, Candidates candidates, BindingContext context)
    {
        var resolution = Resolve(keepsOperands: true);
        return resolution.Accepting.IsEmpty ? Resolve(keepsOperands: false) : resolution;

        OverloadResolution Resolve(bool keepsOperands)
            => ResolveOnEachType(candidates, BindInOrder(arguments, context, (argument, _, afterOthers) => ArgumentInTrial(argument, keepsOperands, afterOthers)));
    }

    /// <summary>
    /// Gets <paramref name="argument"/>, bound with its own type in a trial. If <paramref name="keepsOperands"/>, no operand of a
    /// <c>??</c> becomes text.
    /// </summary>
    private CallArgument ArgumentInTrial(Argument argument, bool keepsOperands, BindingContext context)
    {
        var isFlexible = IsFlexible(argument);
        var (value, bound) = BindInTrial(argument, ExpressionUse.Value with { KeepsOperands = keepsOperands && isFlexible }, context).Value;
        return new(argument, bound, [.. ValueTypes(value)], type => isFlexible ? ConvertsInTrial(argument, type, keepsOperands, context) : CanConvert(bound, type))
        {
            IsUntyped = HasNoTypeOfItsOwn(value),
        };
    }

    /// <summary>Gets <paramref name="argument"/>, whose <paramref name="value"/> has the same type for every overload.</summary>
    private CallArgument SettledArgument(Argument argument, BoundExpression value) => new(argument, value, [value.Type], type => CanConvert(value, type));

    /// <summary>
    /// Gets whether <paramref name="argument"/>, a flexible one in <paramref name="context"/>, converts to <paramref name="type"/>. Bound
    /// against a type, a conditional takes it, and converts each branch to it; the type fits only when every branch converts. A conditional
    /// that fails to bind for another reason fits every type, as an erroneous argument does. One that is, or ends in, a member of the
    /// expected type fits only a type that has the member. If <paramref name="keepsOperands"/>, no operand of a <c>??</c> becomes text.
    /// </summary>
    private bool ConvertsInTrial(Argument argument, TypeSymbol type, bool keepsOperands, BindingContext context)
    {
        var trial = BindInTrial(argument, ExpressionUse.Expecting(type) with { KeepsOperands = keepsOperands }, context).Value.Value;
        return !LacksImplicitMember(trial, type, context.Scope) && (trial.Type == TypeSymbol.Error || CanSettle(trial, type));
    }

    /// <summary>
    /// Gets whether an argument, bound with its own type, has none only because it is a member of
    /// the expected type, or a conditional or <c>??</c> whose branches do not unify or end in such members: every
    /// branch has a value, none of them erroneous, and binding the conditional against a type they
    /// all convert to would report nothing. A conditional that failed for another reason is erroneous instead.
    /// </summary>
    private static bool HasNoTypeOfItsOwn(FlexibleValue argument)
        => ImplicitMemberOf(argument) is not null
            || argument is FlexibleIf or FlexibleWhen or FlexibleTry or FlexibleCoalesce && argument.Type == TypeSymbol.Error && HasOnlyValuedBranches(argument);

    /// <summary>
    /// Gets whether every expression <paramref name="value"/> ends in has a value or never
    /// completes: none is erroneous, of type <c>Unit</c>, or a conditional without one.
    /// </summary>
    private static bool HasOnlyValuedBranches(FlexibleValue value) => value switch
    {
        SettledValue settled => ImplicitMemberOf(settled) is not null || settled.Type.HasValue || settled.Type == TypeSymbol.Nothing,
        FlexibleBlock block => block.Value is { } blockValue && HasOnlyValuedBranches(blockValue),
        FlexibleIf { Else: null } => false,
        PresentValue present => HasOnlyValuedBranches(present.Nullable),
        _ => value.Type != TypeSymbol.Unit && Branches(value).All(HasOnlyValuedBranches),
    };

    /// <summary>
    /// Gets the type that an argument for <paramref name="parameter"/> of <paramref name="function"/>
    /// converts to: that of the parameter, but a .NET one of an array that may hold nulls also takes
    /// one that does not. <c>Print</c> takes every value, also null.
    /// </summary>
    private static TypeSymbol ArgumentType(FunctionSymbol function, ParameterSymbol parameter)
        => function.Intrinsic == Intrinsic.Print ? new NullableTypeSymbol(parameter.Type) : TypeTakenBy(function, parameter.Type);

    /// <summary>
    /// Gets the type that a value converts to when <paramref name="member"/> takes it as one of type
    /// <paramref name="type"/>, in an argument or an assignment. In Silk, that is <paramref name="type"/> itself.
    /// </summary>
    private static TypeSymbol TypeTakenBy(MemberSymbol member, TypeSymbol type) => type switch
    {
        _ when !member.IsOfOtherLanguage => type,
        ArrayTypeSymbol array => array.ForArgument,
        NullableTypeSymbol { UnderlyingType: ArrayTypeSymbol array } => new NullableTypeSymbol(array.ForArgument),
        _ => type,
    };

    /// <summary>
    /// Gets how the argument at <paramref name="position"/> is used by the functions that a call can mean. Its type is not known if they
    /// differ, or if it fills no parameter.
    /// </summary>
    private static ExpressionUse UseOfArgument(int position, ImmutableArray<Fit> meant)
    {
        return meant.Select(UseIn).Distinct().ToList() is [var use] ? use : ExpressionUse.Expecting(TypeSymbol.Error);

        ExpressionUse UseIn(Fit fit) => fit.Mapping.ParameterForArgument[position] is var parameter && parameter < 0 ? ExpressionUse.Expecting(TypeSymbol.Error)
            : fit.Function.Intrinsic == Intrinsic.Print ? ExpressionUse.Printed
            : ExpressionUse.Expecting(ArgumentType(fit.Function, fit.Function.Parameters[parameter]));
    }

    /// <summary>
    /// Binds an argument of a call whose overload is chosen. Inside a trial, where only the
    /// result's type matters, the argument's own trial binding is reused, so calls nested
    /// in arguments are not bound again for every trial of the calls around them.
    /// </summary>
    private BoundExpression BindArgument(Argument argument, ExpressionUse use, BindingContext context)
    {
        var useInTrial = IsFlexible(argument) ? use : ExpressionUse.Value;
        return (_body.IsTrial ? BindInTrial(argument, useInTrial, context).Value : BindAndSettle(argument, use, context)).Bound;
    }

    /// <summary>
    /// Binds the value of an argument, without settling its type, or the variable after its <c>&amp;</c>.
    /// </summary>
    private FlexibleValue BindFlexibleArgument(Argument argument, ExpressionUse use, BindingContext context)
        => argument.Ampersand is null
            ? BindFlexible(argument.Expression, context.IsInArgument ? context : context with { IsInArgument = true }, use)
            : new SettledValue(BindReferenceOperand(argument.Expression, context));

    /// <summary>
    /// Gets whether an argument is a conditional, a <c>??</c> or a member of the expected type, whose type depends on the
    /// parameter it fills. One marked with <c>&amp;</c> is an error whatever its type is.
    /// </summary>
    private static bool IsFlexible(Argument argument)
        => argument.Ampersand is null
            && (WithoutParentheses(argument.Expression) is IfExpression or WhenExpression or TernaryExpression or TryExpression or BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing }
                || EndsInImplicitMember(argument.Expression));

    /// <summary>
    /// Binds <paramref name="argument"/> in <paramref name="context"/> in a trial, used as <paramref name="use"/> says.
    /// </summary>
    private Trial<TriedArgument> BindInTrial(Argument argument, ExpressionUse use, BindingContext context)
        => _body.TryArgument(argument, use, () => BindAndSettle(argument, use, context));

    /// <summary>
    /// Binds <paramref name="argument"/> in <paramref name="context"/>, used as <paramref name="use"/> says, and settles its type.
    /// </summary>
    private TriedArgument BindAndSettle(Argument argument, ExpressionUse use, BindingContext context)
    {
        var value = BindFlexibleArgument(argument, use, context);
        return new(value, Settle(value));
    }

    /// <summary>
    /// Chooses the overload that a call refers to: the most specific candidate that accepts <paramref name="arguments"/>, from the
    /// innermost level that has one. If there is none, the result names the function that the error is about, if it is about one.
    /// </summary>
    private OverloadResolution ResolveOverload(Candidates candidates, IReadOnlyList<CallArgument> arguments)
    {
        var indices = Enumerable.Range(0, arguments.Count);

        bool AcceptsAll(Fit fit) => indices.All(argument => Accepts(fit, arguments, argument));

        // An erroneous argument has no known type, but its '&', or the absence of it, still says what it fits.
        bool AcceptsAllByMarker(Fit fit) => indices.All(argument => FitsByMarker(fit, arguments, argument) && Accepts(fit, arguments, argument));

        var (levels, unusable) = candidates;
        var names = ArgumentNames(arguments.Select(static argument => argument.Syntax));
        var fittingByLevel = FittingByLevel(candidates, names);

        // A .NET member that another hides is left out where that one fits. They
        // have the same parameter types, so the arguments are tried against those of the hidden
        // one as the names and defaults of the other place them.
        FunctionSymbol? FittingHider(Fit fit) => fit.Function is MetadataFunction { Hiders: var hiders }
            ? hiders.FirstOrDefault(hider => FitsOf(hider, names, candidates).Exists(hiding => AcceptsAllByMarker(fit with { Mapping = hiding.Mapping })))
            : null;

        // The applicable candidates of the innermost level that has any.
        List<Fit>? InnermostApplicable(Predicate<Fit> accepts)
        {
            var applicableByLevel = fittingByLevel.Select(fits => fits.FindAll(fit => accepts(fit) && FittingHider(fit) is null));
            if (candidates.IsSuper)
                applicableByLevel = WithoutAbstractBesideDefault([.. applicableByLevel], candidates);
            return applicableByLevel
                .Select(applicable => WithoutExtended(applicable, candidates))
                .FirstOrDefault(static applicable => applicable.Count > 0);
        }

        var innermostApplicable = InnermostApplicable(AcceptsAllByMarker);
        var ignoresMarkers = innermostApplicable is null && arguments.Any(static argument => argument.IsErroneous);
        if (ignoresMarkers)
            innermostApplicable = InnermostApplicable(AcceptsAll);
        if (innermostApplicable is { } applicable)
        {
            // That a 'T?' is closer than a supertype of 'T' decides only a call that is ambiguous without it.
            var chosen = ChooseMostSpecific(applicable, arguments, candidates);
            if (chosen is OverloadResolution.Ambiguous)
                chosen = ChooseMostSpecific(applicable, arguments, candidates, comparesUnderlyingTypes: true);

            // No valid argument with these markers fits any of the candidates, so none makes the call ambiguous between them.
            var followsFromErrors = ignoresMarkers && chosen is OverloadResolution.Ambiguous;

            // When only one candidate fits by arity and names, there is no choice.
            var isChoice = fittingByLevel.Sum(static fits => fits.Count) > 1;
            return followsFromErrors || isChoice && DependsOnUnknownTypes(applicable, (chosen as OverloadResolution.Chosen)?.Fit, arguments)
                ? new OverloadResolution.Unknown([.. applicable])
                : chosen;
        }

        List<Fit> fitting = [.. fittingByLevel.SelectMany(static fits => fits)];

        // Where only hidden members accept the arguments, the call is of a member that hides one,
        // and which is not a candidate: one that no program can use, or one of the other kind.
        var hider = fitting
            .Where(AcceptsAll)
            .Select(FittingHider)
            .FirstOrDefault(static hider => hider is not null);
        if (hider is not null)
            return new OverloadResolution.Blocked(hider, AcceptsArguments: true);
        var unusableFitting = FittingByArityAndNames(unusable, names);
        var unusableAccepting = unusableFitting
            .Where(fit => indices.All(i => Accepts(fit, arguments, i) || IsArrayForParams(fit, i, arguments[i].Value)))
            .ToList();
        if ((unusableAccepting.Count > 0 || fitting.Count > 0 ? unusableAccepting : unusableFitting) is { Count: > 0 } blocked)
            return new OverloadResolution.Blocked(LeastBlocked(blocked.Select(static fit => fit.Function)), AcceptsArguments: unusableAccepting.Count > 0);

        // Where no program can use anything of the name, that is why the call fails, whatever its arguments are.
        if (levels.IsEmpty && !unusable.IsEmpty)
            return new OverloadResolution.Blocked(LeastBlocked(unusable), AcceptsArguments: false);

        if (levels is [[var only]])
            return new OverloadResolution.Chosen(ClosestNaming(only, names, candidates), AcceptsArguments: false);

        return fitting.Count == 1
            ? new OverloadResolution.Chosen(fitting[0], AcceptsArguments: false)
            : new OverloadResolution.NoneFits(AreArgumentsReportedOnTheirOwnAllThatFail(fitting, arguments));
    }

    /// <summary>
    /// Gets the ways in which arguments named <paramref name="names"/> fill the parameters of the candidates of each level.
    /// </summary>
    private List<List<Fit>> FittingByLevel(Candidates candidates, string?[] names) =>
    [
        .. candidates.Levels.Select(level => level
            .SelectMany(function => FitsOf(function, names, candidates))
            .DistinctBy(static fit => (fit.Function, fit.NamedBy, fit.Defaults))
            .ToList()),
    ];

    /// <summary>
    /// Gets whether the parameter that the argument at <paramref name="position"/> fills takes it. Whether an erroneous argument has the
    /// right <c>&amp;</c> doesn't count.
    /// </summary>
    private bool Accepts(Fit fit, IReadOnlyList<CallArgument> arguments, int position)
    {
        var argument = arguments[position];
        if (!FitsByMarker(fit, arguments, position))
            return argument.IsErroneous;

        var parameter = fit.ParameterFor(position);
        return parameter.TakesVariable ? FindMismatch(argument.Value, parameter) is null : argument.ConvertsTo(ArgumentType(fit.Function, parameter));
    }

    /// <summary>
    /// Gets whether the argument at <paramref name="position"/> has a <c>&amp;</c> exactly if it fills a <c>ref</c> or <c>out</c> parameter.
    /// </summary>
    private static bool FitsByMarker(Fit fit, IReadOnlyList<CallArgument> arguments, int position)
        => arguments[position].IsReference == fit.ParameterFor(position).TakesVariable;

    /// <summary>
    /// Gets <paramref name="candidates"/>, the methods or indexers of a value whose type is a .NET one, with those that several
    /// interfaces declare as one, as <see cref="InheritedMembers.InterfaceMethodsOf"/> gives them for a type of the program. One that another
    /// hides still counts for itself where that one does not fit the call.
    /// </summary>
    private Candidates WithOneForSeveralInterfaces(Candidates candidates)
    {
        ImmutableArray<FunctionSymbol> members = [.. candidates.Levels
            .SelectMany(static level => level)
            .Where(static member => member is MetadataFunction { DeclaringType.IsInterface: true, Hiders.IsEmpty: true } && !member.IsStatic)];
        return members.Length < 2 ? candidates : candidates with
        {
            Levels = [.. candidates.Levels.Select(level => _inherited.WithoutRepeated([.. level], AreDistinct).ToImmutableArray())],
            InterfaceMembers = members,
        };

        bool AreDistinct(FunctionSymbol first, FunctionSymbol second)
            => !members.Contains(first)
                || !members.Contains(second)
                || first.HasOtherDefaultsThan(second)
                || _comparison.FindMostSpecific([.. members.Where(member => MemberSignatures.AreSame(member, first))]) is null;
    }

    /// <summary>
    /// Gets the candidates on <c>super</c> that accept the arguments, by level, without the abstract methods of interfaces if
    /// a default is among them at any level. On <c>super&lt;T&gt;</c>, the methods that the interface <c>T</c>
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
    /// left out only where that is so for each of them. Where the call can mean both kinds, a static method is also
    /// left out if one of an unrelated interface that is not static is there.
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
            => declarations.Exists(others => others.Exists(other => other.IsStatic == declaration.IsStatic && IsInExtending(other, declaration)));

        bool IsExtendedByStatic(List<FunctionSymbol> ofObjects)
            => applicable.Exists(other => other.Function.IsStatic
                && other.Function.ContainingType is { IsInterface: true } type
                && ofObjects.TrueForAll(method => !method.IsStatic && method.ContainingType is { } declaring && type.AllInterfaces.Contains(declaring)));

        static bool ComesBeforeStatic(List<FunctionSymbol> ofObjects, FunctionSymbol function)
            => function.IsStatic
                && function.ContainingType is { IsInterface: true } type
                && ofObjects.TrueForAll(method => !method.IsStatic && method.ContainingType is { IsInterface: true } declaring && declaring != type);

        static bool IsInExtending(FunctionSymbol function, FunctionSymbol other) => (function, other) switch
        {
            // An override in a .NET class is at the level of the base class, so only interfaces are compared.
            (MetadataFunction { DeclaringType.Kind: MetadataTypeKind.Interface } dotNet, MetadataFunction extended)
                => dotNet.IsInMoreDerivedTypeThan(extended),
            ({ ContainingType: InterfaceSymbol type }, { ContainingType: { IsInterface: true } extended }) => type.AllInterfaces.Contains(extended),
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

        List<FunctionSymbol> methods = function.Visibility == Visibility.Private || function.IsStatic || function is MetadataFunction { Hiders.IsEmpty: false }
            ? []
            : [.. candidates.InterfaceMembers.Where(member => MemberSignatures.AreSame(member, function))];
        if (candidates.IsSuper && methods.Exists(static member => !member.IsAbstract))
            methods.RemoveAll(static member => member.IsAbstract);
        return methods.Count > 0 ? methods : [function];
    }

    /// <summary>
    /// Chooses among <paramref name="applicable"/>, the candidates of one level that accept the arguments. If
    /// <paramref name="comparesUnderlyingTypes"/>, a <c>T?</c> also counts as more specific than a supertype of <c>T</c>.
    /// </summary>
    private OverloadResolution ChooseMostSpecific(
        List<Fit> applicable, IReadOnlyList<CallArgument> arguments, Candidates candidates, bool comparesUnderlyingTypes = false)
    {
        // The candidates no other is more specific than. Only one of these can be the one the call refers to.
        var unbeaten = applicable.FindAll(fit => !applicable.Exists(other => IsCloser(other, fit)));

        // The candidates the call is ambiguous between, unless there is only one. Between unrelated types, one can be more specific
        // than a second and that than a third, but not the first than the third, or even the third than the first.
        var best = unbeaten switch
        {
            [] => WithoutLeastSpecific(applicable),
            [var only] => applicable.FindAll(fit => !IsCloser(only, fit)),
            _ => unbeaten,
        };

        if (best.Count == 1)
            return new OverloadResolution.Chosen(best[0], AcceptsArguments: true);

        // A tie an earlier error may cause is left unbroken: fixing that error could make
        // any of the tied candidates, with or without defaults, the right one.
        if (IsAmbiguityFromErrors(best, arguments))
            return new OverloadResolution.Unknown([.. applicable]);

        // On a tie, the candidates that fill no parameter from a default win.
        if (unbeaten.Exists(static fit => !fit.FillsFromADefault))
            best = best.FindAll(static fit => !fit.FillsFromADefault);

        // Of those left, one that takes a value wins over one that takes a reference to a variable.
        best = best.FindAll(fit => !best.Exists(other => unbeaten.Contains(other) && TakesMoreByValue(other, fit, arguments.Count)));

        if (best.Count == 1)
            return new OverloadResolution.Chosen(best[0], AcceptsArguments: true);

        // Declarations of one method are separate candidates where the type of none fits all the others. The names can leave
        // some whose types do fit, unless those of one put the arguments in other places than those of another.
        if (!best[0].FillsFromADefault
            && best.TrueForAll(fit => fit.HasSamePlacesAs(best[0]))
            && _inherited.FindOneForAll([.. best.Select(static fit => fit.Function)], candidates.IsSuper) is { } one)
        {
            return new OverloadResolution.Chosen(best.Find(fit => fit.Function == one), AcceptsArguments: true);
        }

        // A call that fits one method by the names or default values of several declarations is ambiguous between these.
        ImmutableArray<FunctionSymbol> functions = DeclarationsBy(static fit => fit.Function);
        if (best[0].FillsFromADefault && DeclarationsBy(static fit => fit.DefaultsFrom) is { Length: > 1 } withDefaults && _inherited.AreOfSeveralInterfaces(withDefaults))
            return new OverloadResolution.Ambiguous([.. best], withDefaults);
        if (functions.Length == 1)
            functions = DeclarationsBy(static fit => fit.NamedBy);
        return new OverloadResolution.Ambiguous([.. best], functions);

        bool IsCloser(Fit first, Fit second) => IsMoreSpecific(first, second, arguments, candidates, comparesUnderlyingTypes);

        // Where each candidate is less specific than another, some are so in a circle. Leaves out those that are only below one.
        List<Fit> WithoutLeastSpecific(List<Fit> fits)
        {
            var others = fits.FindAll(fit => fits.Exists(other => IsCloser(fit, other)));
            return others.Count == fits.Count ? fits : WithoutLeastSpecific(others);
        }

        ImmutableArray<FunctionSymbol> DeclarationsBy(Func<Fit, FunctionSymbol> declaration) => [.. best.Select(declaration).Distinct()];
    }

    /// <summary>
    /// Gets whether the choice among <paramref name="applicable"/> relies on supertypes that are not known: one of them takes a value
    /// as such a supertype, and the <paramref name="chosen"/> one, if there is one, does not take the value's own type.
    /// </summary>
    private bool DependsOnUnknownTypes(List<Fit> applicable, Fit? chosen, IReadOnlyList<CallArgument> arguments)
        => arguments.Index().Any(argument => argument.Item.ValueTypes.Any(type =>
            chosen?.ParameterTypeFor(argument.Index) != type
                && applicable.Exists(fit => _types.MayDeriveFrom(type, fit.ParameterTypeFor(argument.Index)))));

    /// <summary>
    /// Gets the types of the values that <paramref name="value"/> can give: those of the branches of a conditional
    /// or <c>??</c>, or otherwise its own.
    /// </summary>
    private static IEnumerable<TypeSymbol> ValueTypes(FlexibleValue value) => value switch
    {
        FlexibleBlock { Value: { } blockValue } => ValueTypes(blockValue),
        FlexibleIf { Else: not null } or FlexibleWhen or FlexibleTry or FlexibleCoalesce => Branches(value).SelectMany(ValueTypes),
        PresentValue present => ValueTypes(present.Nullable).Where(static type => type != TypeSymbol.Null).Select(static type => type.NonNullable),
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
    /// chosen, so the result is the same for each candidate among them. It is the first of those whose type fits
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
            => declaration.Obstacle is null && _comparison.FitsAll(declaration, declarations));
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
            if (!fits.Exists(other => other.HasSamePlacesAs(fit) && !(fit.FillsFromADefault && other.DefaultsFrom.HasOtherDefaultsThan(fit.DefaultsFrom))))
                fits.Add(fit);

            bool HasTheDefaults(FunctionSymbol declaration) => !declaration.HasOtherDefaultsThan(defaults);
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
    /// there are no others. A call on <c>super</c> uses only the function, and so does one of declarations that
    /// are separate candidates because the type of none fits all: the names can then say which one is meant. A member that hides
    /// a method and is no candidate, because it is static or no program can use it, is not one of the declarations.
    /// </summary>
    private List<FunctionSymbol> SameMethodDeclarations(FunctionSymbol function, Candidates candidates)
        => !candidates.IsSuper
            && InterfaceMethodsFor(function, candidates) is { Count: > 1 } all
            && all.Contains(function)
            && !(_comparison.FindMostSpecific(all) is null && all.Exists(other => other != function && IsCandidate(other, candidates)))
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
    /// parameter, which takes its elements instead.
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
    private static FunctionSymbol LeastBlocked(IEnumerable<FunctionSymbol> functions)
        => functions.MinBy(static function => function.Obstacle?.Rank ?? throw new UnreachableException("An unusable function has an obstacle."))
            ?? throw new UnreachableException("There is an unusable function.");

    /// <summary>
    /// Gets whether a call that no overload accepts fails only because of arguments that have an error of their own: one without a
    /// value, or a conditional whose branches do not unify.
    /// </summary>
    private bool AreArgumentsReportedOnTheirOwnAllThatFail(List<Fit> fitting, IReadOnlyList<CallArgument> arguments)
    {
        bool IsReportedOnItsOwn(int i)
            => arguments[i] is var argument && (argument.Value.Type == TypeSymbol.Unit || argument.IsUntyped && !EndsInImplicitMember(argument.Syntax.Expression));

        var indices = Enumerable.Range(0, arguments.Count);
        return indices.Any(IsReportedOnItsOwn)
            && fitting.Any(fit => indices.All(i => IsReportedOnItsOwn(i) || Accepts(fit, arguments, i)));
    }

    /// <summary>
    /// Gets whether an ambiguity between <paramref name="tied"/> may follow from an error that has been reported: that of an argument
    /// for which they have different types, or that <c>vararg</c> is not yet supported.
    /// </summary>
    private static bool IsAmbiguityFromErrors(List<Fit> tied, IReadOnlyList<CallArgument> arguments)
        => tied.Skip(1).Any(fit => !HaveSameVarargParameters(tied[0].Function, fit.Function))
        || Enumerable.Range(0, arguments.Count).Any(i =>
            arguments[i].IsErroneous && tied.Exists(fit => fit.ParameterTypeFor(i) != tied[0].ParameterTypeFor(i)));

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
    /// Gets whether <paramref name="first"/> is more specific than <paramref name="second"/>: at least one argument fits its parameter
    /// better there, and none fits it worse.
    /// </summary>
    /// <param name="comparesUnderlyingTypes">Whether <c>T?</c> also fits better than a supertype of <c>T</c>.</param>
    private bool IsMoreSpecific(Fit first, Fit second, IReadOnlyList<CallArgument> arguments, Candidates candidates, bool comparesUnderlyingTypes)
    {
        var better = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i].IsErroneous)
                continue;

            var value = arguments[i].Value;
            var type = arguments[i].IsUntyped ? null : WithoutElementNullability(value.Type);
            var (firstType, secondType) = (TypeToCompare(first, i, type), TypeToCompare(second, i, type));
            if (FitsBetter(type, secondType, firstType))
                return false;

            var fitsBetter = FitsBetter(type, firstType, secondType);
            better |= fitsBetter;

            // Of two types that a smart-cast value has, neither of which converts to the other, the first in their order counts.
            var (firstRank, secondRank) = (RankOf(value, firstType), RankOf(value, secondType));
            if (firstRank != secondRank && !IsImplicitConversion(firstType, secondType) && !IsImplicitConversion(secondType, firstType))
            {
                if (secondRank < firstRank)
                    return false;
                better = true;
            }
            else if (comparesUnderlyingTypes && !fitsBetter)
            {
                if (IsNullableSubtype(secondType, firstType))
                    return false;
                better |= IsNullableSubtype(firstType, secondType);
            }
        }

        return better;

        // Conversions between numbers do not count, as in C#: 'Int?' is not closer than 'Double' for an 'Int'.
        bool IsNullableSubtype(TypeSymbol type, TypeSymbol supertype)
            => type is NullableTypeSymbol { UnderlyingType: var underlying } && _core.IsSubtype(underlying, supertype);

        // Gets how many types that count more a smart-cast value has, or a branch of the argument that is one.
        int RankOf(BoundExpression argument, TypeSymbol type) => argument switch
        {
            BoundIfExpression { Else: { } @else } conditional => Math.Max(RankOf(conditional.Then, type), RankOf(@else, type)),
            BoundWhenExpression conditional => conditional.Entries.Select(static entry => entry.Body).Append(conditional.Else).OfType<BoundExpression>()
                .Select(body => RankOf(body, type)).DefaultIfEmpty().Max(),
            BoundTryExpression attempt => attempt.Catches.Select(static clause => clause.Body).Prepend(attempt.Body).Max(body => RankOf(body, type)),
            BoundBlockExpression { Value: { } value } => RankOf(value, type),
            BoundNullCoalescingExpression coalesce => Math.Max(RankOf(coalesce.Left, type), RankOf(coalesce.Right, type)),
            BoundConversionExpression { Operand: var operand } when operand.Type.NonNullable == argument.Type.NonNullable => RankOf(operand, type),
            _ when AsEachType(argument).ToList() is { Count: > 1 } types => types.TakeWhile(value => !IsImplicitConversion(value.Type.NonNullable, type)).Count(),
            _ => 0,
        };

        // What .NET says about the elements of an array does not choose the overload.
        static TypeSymbol WithoutElementNullability(TypeSymbol type) => type switch
        {
            ArrayTypeSymbol array => array.WithoutNullability,
            NullableTypeSymbol { UnderlyingType: ArrayTypeSymbol array } => new NullableTypeSymbol(array.WithoutNullability),
            _ => type,
        };

        // Neither does what it says about a reference type, as in C#: each takes null here, and matches its type exactly with
        // or without '?', so that 'int?' is more specific than 'object'.
        TypeSymbol TypeToCompare(Fit fit, int argument, TypeSymbol? argumentType)
        {
            var type = WithoutElementNullability(fit.ParameterTypeFor(argument));
            if (type.NonNullable is not { HasValue: true, IsValueType: false } withoutNull
                || !IsOfDotNet(fit.Function) && !InterfaceMethodsFor(fit.Function, candidates).Exists(IsOfDotNet))
            {
                return type;
            }

            return argumentType?.NonNullable == withoutNull ? argumentType : new NullableTypeSymbol(withoutNull);
        }

        // An override has the parameter types of what it overrides, and so have the declarations that several interfaces have.
        static bool IsOfDotNet(FunctionSymbol function)
            => function is MetadataFunction || function.Overridden is { } overridden && IsOfDotNet(overridden) || function.Implemented.Any(IsOfDotNet);
    }

    /// <summary>
    /// Gets whether <paramref name="first"/> takes by value some of the <paramref name="argumentCount"/> arguments that
    /// <paramref name="second"/> takes through an <c>in</c> or <c>ref readonly</c> parameter, and the reverse is so for none.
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
    /// type. Each may have a <c>?</c>, but <paramref name="first"/> only if <paramref name="second"/> has one too, as in C#.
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
            (false, false) => (first is not NullableTypeSymbol || second is NullableTypeSymbol)
                && argument?.NonNullable is { IsInteger: true }
                && first.NonNullable.IsInteger
                && second.NonNullable.NumericKind == NumericKind.FloatingPoint,
            _ => false,
        };
    }

    /// <summary>
    /// Reports why a call refers to no function, unless the reason has been reported.
    /// </summary>
    private void ReportFailedChoice(OverloadResolution resolution, ArgumentList list, List<BoundExpression> bound, Candidates candidates, BindingContext context)
    {
        // An argument without a value fits no overload, and says why better than the call's own error.
        if (resolution is OverloadResolution.Blocked or OverloadResolution.NoneFits or OverloadResolution.Unknown)
            CheckHaveValues(bound);

        var name = list.Name;
        switch (resolution)
        {
            case OverloadResolution.OfUnresolvedType { Type: var type }:
                _ = _writtenTypes.GetOnlyType(_diagnostics, type, name, context.Scope, HiddenNamesAt(context));
                break;
            case OverloadResolution.Blocked { By: { Obstacle: { } obstacle } unusable }:
                ReportObstacle(name, unusable.ContainingType!, unusable.MemberName, obstacle);
                break;
            case OverloadResolution.Blocked { By: var hider }:
                _diagnostics.Add(WrongKindError(hider.Name, name, NamedTypeOf(hider.Owner), isStatic: !hider.IsStatic, context));
                break;
            case OverloadResolution.Ambiguous { Between: var between }:
                ReportAmbiguousCall(name, candidates, between, context.Scope);
                break;
            case OverloadResolution.NoneFits { IsReportedAtArguments: false }:
                var count = _diagnostics.Count;
                ImmutableArray<FunctionSymbol> all = [.. candidates.All];
                _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, name, CandidateNotes(all, name), all[0].DisplayName);
                NoteNullArguments(count, list.Arguments, bound, candidates, context);
                break;
            case OverloadResolution.NoneFits or OverloadResolution.Unknown:
                break;
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>
    /// Reports a call at <paramref name="name"/> that is ambiguous <paramref name="between"/> several of <paramref name="candidates"/>.
    /// </summary>
    private void ReportAmbiguousCall(TextSpan name, Candidates candidates, ImmutableArray<FunctionSymbol> between, Scope scope)
    {
        if (!_inherited.AreOfSeveralInterfaces(between))
        {
            // Overloads share a name, but .NET ones that are inherited have different types.
            _diagnostics.Report(DiagnosticDescriptors.Binder.AmbiguousCall, name, CandidateNotes(between, name), candidates.All.First().DisplayName, between.Length);
        }
        else if (candidates is { IsSuper: true, CalledOn: { } type })
        {
            _diagnostics.Add(AmbiguousSuperError(type, between[0].Name, between, name, UseSite.Of(type, isStatic: false, scope)));
        }
        else
        {
            // The type of one of them can fit that of another, but not that of a third.
            var (first, second) = between
                .SelectMany(one => between.Select(other => (First: one, Second: other)))
                .FirstOrDefault(pair => _comparison.HaveAmbiguousTypes(pair.First, pair.Second), (First: between[0], Second: between[1]));
            _diagnostics.Add(AmbiguousMemberError(first, second, name, scope));
        }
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

    /// <summary>Gets the name of each argument, or <see langword="null"/> for a positional one.</summary>
    private static string?[] ArgumentNames(IEnumerable<Argument> arguments)
        => [.. arguments.Select(static argument => argument.Name?.Value as string)];

    /// <summary>
    /// The functions a name refers to at one lookup level.
    /// </summary>
    private readonly record struct FunctionLevel(LookupPosition Level, IEnumerable<FunctionSymbol> Functions);

    /// <summary>
    /// The functions, methods or constructors a call may refer to, or the indexers a subscript may.
    /// </summary>
    /// <param name="Levels">Those that can be used, by lookup level, innermost first, without empty levels.</param>
    /// <param name="Unusable">The .NET methods or indexers of the name that no program can use, which are not candidates.</param>
    private readonly record struct Candidates(ImmutableArray<ImmutableArray<FunctionSymbol>> Levels, ImmutableArray<FunctionSymbol> Unusable)
    {
        /// <summary>Gets those of every level.</summary>
        public IEnumerable<FunctionSymbol> All => Levels.SelectMany(static level => level);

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
        /// Gets whether the name may mean something else than the type whose constructors these are, which is not known. That no
        /// candidate fits is then not reported either.
        /// </summary>
        public bool MayMissConstructors { get; init; }

        /// <summary>Gets whether they are the methods that a call on <c>super</c> can mean.</summary>
        public bool IsSuper { get; init; }

        /// <summary>
        /// Gets those that have the default values of an interface method, which they implement only in the class that the call
        /// is made on, each with that method. It is <see langword="null"/> if there are none.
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
        /// several of them (see <see cref="InheritedMembers.InterfaceMethodsOf"/> and <see cref="WithOneForSeveralInterfaces"/>).
        /// </summary>
        public ImmutableArray<FunctionSymbol> InterfaceMembers { get; init; } = [];

        /// <summary>
        /// Gets the candidates that a smart-cast value has through each other type, which count where those before them do not
        /// accept the arguments, with the value as one of that type.
        /// </summary>
        public IReadOnlyList<(BoundExpression Receiver, Candidates Candidates)> OnOtherTypes { get; init; } = [];
    }

    /// <summary>
    /// The answer to which overload a call refers to: one of the records below.
    /// </summary>
    private abstract record OverloadResolution
    {
        private OverloadResolution()
        {
        }

        /// <summary>Gets the candidates that accept the arguments and that the call can mean, as far as is known.</summary>
        public virtual ImmutableArray<Fit> Accepting => [];

        /// <summary>
        /// Gets which of <see cref="Candidates.OnOtherTypes"/> were chosen from, or <see langword="null"/> for the candidates themselves.
        /// </summary>
        public (BoundExpression Receiver, Candidates Candidates)? On { get; init; }

        /// <summary>The call refers to one function.</summary>
        /// <param name="Fit">The function, with the way the arguments fill its parameters.</param>
        /// <param name="AcceptsArguments">Whether it is known to accept the arguments. If not, it is the only one that can be meant.</param>
        public sealed record Chosen(Fit Fit, bool AcceptsArguments) : OverloadResolution
        {
            /// <inheritdoc/>
            public override ImmutableArray<Fit> Accepting => AcceptsArguments ? [Fit] : [];
        }

        /// <summary>Several candidates accept the arguments, and none is more specific than the others.</summary>
        /// <param name="Tied">The candidates.</param>
        /// <param name="Between">The declarations that the error names.</param>
        public sealed record Ambiguous(ImmutableArray<Fit> Tied, ImmutableArray<FunctionSymbol> Between) : OverloadResolution
        {
            /// <inheritdoc/>
            public override ImmutableArray<Fit> Accepting => Tied;
        }

        /// <summary>No candidate accepts the arguments, because of a member that is not a candidate.</summary>
        /// <param name="By">One that no program can use, or one of the other kind that hides those that would accept them.</param>
        /// <param name="AcceptsArguments">Whether <paramref name="By"/> accepts the arguments.</param>
        public sealed record Blocked(FunctionSymbol By, bool AcceptsArguments) : OverloadResolution;

        /// <summary>No candidate accepts the arguments, and several can be meant.</summary>
        /// <param name="IsReportedAtArguments">Whether only arguments that have an error of their own do not fit.</param>
        public sealed record NoneFits(bool IsReportedAtArguments) : OverloadResolution;

        /// <summary>The function depends on something that is not known because it has an error, which has been reported.</summary>
        /// <param name="Possible">The candidates that it can be, or none if it can also be a function that is not known.</param>
        public sealed record Unknown(ImmutableArray<Fit> Possible) : OverloadResolution
        {
            /// <inheritdoc/>
            public override ImmutableArray<Fit> Accepting => Possible;
        }

        /// <summary>The call creates an object of <paramref name="Type"/>, which is ambiguous or not known.</summary>
        public sealed record OfUnresolvedType(TypeLookup Type) : OverloadResolution;
    }

    /// <summary>
    /// A trial binding of a call argument, against a type or with its own.
    /// </summary>
    /// <param name="Value">The argument before it settles, whose branches, for a conditional, can each be tested against a type.</param>
    /// <param name="Bound">The argument settled on its type.</param>
    private readonly record struct TriedArgument(FlexibleValue Value, BoundExpression Bound);

    /// <summary>
    /// A candidate whose parameters a call's arguments fill, with the way they fill them.
    /// </summary>
    /// <param name="Function">The candidate.</param>
    /// <param name="Mapping">The way the arguments fill its parameters.</param>
    /// <param name="NamedBy">The declaration whose parameter names the arguments use (see <see cref="SameMethodDeclarations"/>).</param>
    /// <param name="Defaults">
    /// The declaration whose default values omitted arguments have, or <see langword="null"/> if they are those that
    /// <paramref name="Function"/> has itself.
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
