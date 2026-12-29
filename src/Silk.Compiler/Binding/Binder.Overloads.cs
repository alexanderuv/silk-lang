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
    // The functions and constructors that have the name and signature of another one, and those others.
    private readonly HashSet<FunctionSymbol> _duplicates = [];

    /// <summary>
    /// Declares <paramref name="function"/> at the top level or as a member of its type, beside
    /// earlier overloads of its name when their parameter types or modifiers differ. When an earlier
    /// overload has the same ones, reports the function and returns false. For a top-level function that
    /// may be the constructor of a type, which is reported itself when its type is declared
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
        }

        ScopeOf(function).AddValueCandidate(function);
        return true;
    }

    /// <summary>
    /// Reports that <paramref name="overload"/> has the name and signature of <paramref name="previous"/>,
    /// which is declared before it.
    /// </summary>
    private void ReportDuplicateOverload(FunctionSymbol overload, FunctionSymbol previous)
    {
        _duplicates.UnionWith([overload, previous]);
        ImmutableArray<DiagnosticNote> notes = [NoteAtPrevious(previous, DeclarationSpan(previous))];
        if (HaveSameSignature(overload, previous))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateOverload, DeclarationSpan(overload), notes, SignatureWithTypes(overload), AdviceOnDuplicate(overload, previous));
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.OverloadsDifferOnlyInNull, DeclarationSpan(overload), notes, NameOf(previous, new TypeNames(TypesIn(previous))));
    }

    /// <summary>
    /// Gets a note at <paramref name="declaredAt"/> about <paramref name="previous"/>, which keeps another function from being declared.
    /// </summary>
    private static DiagnosticNote NoteAtPrevious(FunctionSymbol previous, TextSpan declaredAt)
        => new(declaredAt, $"{(previous is ConstructorSymbol ? "Constructor" : "Previous declaration of")} '{SignatureWithNames(previous, new TypeNames(TypesIn(previous)))}'");

    /// <summary>
    /// Gets whether the declaration of <paramref name="function"/> has been reported for its parameters or because it has the
    /// signature of another one, or will be for its missing <c>override</c>. Which calls it is meant to accept is then not known.
    /// A .NET function is not declared in the program, so it has no such error. A method that has failed already is no candidate
    /// (see <see cref="MayMeanFailedMember(DeclaredTypeSymbol, string)"/>).
    /// </summary>
    private bool HasErrorInDeclaration(FunctionSymbol function)
        => function is not MetadataFunction
            && (HasFailedParameters(function)
                || _duplicates.Contains(function)
                || _membersBesideExplicit.Exists(beside => beside.Member == function) && WillBeReportedWithoutOverride(function));

    /// <summary>
    /// Finds the function declared beside <paramref name="function"/>, which is not declared yet, that
    /// has the same name and signature, the first in the source if there are several.
    /// </summary>
    private FunctionSymbol? FindDuplicate(FunctionSymbol function)
        => OverloadsOf(function).Where(other => HaveSameDotNetSignature(other, function)).MinBy(static other => DeclarationSpan(other).Start);

    /// <summary>
    /// Gets the functions declared so far under the name of <paramref name="function"/>, where it is
    /// declared. Those of a top-level function include the constructors of a type.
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
    private static bool HaveSameSignature(FunctionSymbol first, FunctionSymbol second) => HaveSameSignature(first, second, static type => type);

    /// <summary>
    /// Gets whether two functions have the <see cref="HaveSameSignature(FunctionSymbol, FunctionSymbol)">same signature</see>
    /// for .NET, where the <c>?</c> of a reference type does not count.
    /// </summary>
    private static bool HaveSameDotNetSignature(FunctionSymbol first, FunctionSymbol second) => HaveSameSignature(first, second, static type => type.DotNetType);

    private static bool HaveSameSignature(FunctionSymbol first, FunctionSymbol second, Func<TypeSymbol, TypeSymbol> comparedType)
    {
        if (first.Parameters.Count != second.Parameters.Count)
            return false;

        for (var i = 0; i < first.Parameters.Count; i++)
        {
            var (parameter, other) = (first.Parameters[i], second.Parameters[i]);
            if (parameter.Type == TypeSymbol.Error || comparedType(parameter.Type) != comparedType(other.Type))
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
    /// overload, so the arguments are bound first. A flexible one is a conditional, a <c>??</c> or a member of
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
    /// accepts the arguments.
    /// </param>
    /// <param name="context">The context at the call.</param>
    private (List<BoundExpression> Arguments, OverloadResolution Resolution) BindArgumentsAndResolveOverload(
        SeparatedList<Argument> arguments,
        Candidates candidates,
        BindingContext context)
    {
        if (!arguments.Any(IsFlexible))
        {
            List<BoundExpression> boundFirst = BindInOrder(arguments, context, (argument, i, afterOthers) => BindArgument(argument, IsLogical(argument.Expression) ? UseOfLogical(i) : ExpressionUse.Value, afterOthers));
            return (boundFirst, ResolveOnEachType(candidates, onType => ResolveOverload(
                onType, arguments, boundFirst, [.. boundFirst.Select(static argument => (IReadOnlyList<TypeSymbol>)[argument.Type])],
                (i, type) => CanConvert(boundFirst[i], type), static _ => false)));
        }

        // A name with a single candidate refers to it whatever the arguments, unless it is also
        // the name of a type whose constructors are not known, or may be that of another function,
        // or the arguments can have the parameter names of another declaration of the candidate.
        var resolution = candidates is { Levels: [[var only]], Unusable.IsEmpty: true, UnresolvedType: null, MayMissInherited: false, MayMissConstructors: false, OnOtherTypes.Count: 0 }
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
        List<BoundExpression> bound = BindInOrder(arguments, context, (argument, i, afterOthers) => BindArgument(argument, UseOf(argument, i), afterOthers));
        return (bound, resolution);

        // What a '||' or '&&' is for only decides which notes its error gets. Several overloads must agree on that.
        ExpressionUse UseOfLogical(int i)
            => candidates.UnresolvedType is null
                && candidates.OnOtherTypes.Select(static other => other.Candidates).Prepend(candidates).SelectMany(static onType => onType.Levels.SelectMany(static level => level))
                    .Select(function => ArgumentUses(function, function, arguments)[i])
                    .Where(static use => use.ExpectedType != TypeSymbol.Error).Distinct().ToList() is [var only] ? only : ExpressionUse.Unclear;

        ExpressionUse UseOf(Argument argument, int i)
            => uses is null || (isAmbiguous && EndsInImplicitMember(argument.Expression)) ? ExpressionUse.Misplaced
                : IsLogical(argument.Expression) && !uses[i].IsUnclear ? UseOfLogical(i)
                : uses[i];
    }

    /// <summary>
    /// Chooses with <paramref name="resolve"/> among <paramref name="candidates"/>, or, if none of them accepts the arguments,
    /// among the first of <see cref="Candidates.OnOtherTypes"/> of which one does.
    /// </summary>
    private static OverloadResolution ResolveOnEachType(Candidates candidates, Func<Candidates, OverloadResolution> resolve)
    {
        var resolution = resolve(candidates);
        if (IsAccepted(resolution))
            return resolution;

        foreach (var other in candidates.OnOtherTypes)
        {
            if (resolve(other.Candidates) is var onOther && IsAccepted(onOther))
                return onOther with { On = other };
        }

        return resolution;
    }

    /// <summary>
    /// Gets whether <paramref name="resolution"/> found candidates that accept the arguments.
    /// </summary>
    private static bool IsAccepted(OverloadResolution resolution) => resolution is { IsApplicable: true, Best.IsEmpty: false };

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
        var resolution = ResolveOnEachType(candidates, onType => ResolveOverloadByTrials(arguments, onType, context, keepsOperands: true));
        return IsAccepted(resolution) ? resolution : ResolveOnEachType(candidates, onType => ResolveOverloadByTrials(arguments, onType, context, keepsOperands: false));
    }

    /// <summary>
    /// Chooses among several candidates by trial bindings of the arguments: each
    /// argument's own type, and, for a flexible argument, whether it, or each of its branches, converts
    /// to each candidate's parameter type when bound against it. If <paramref name="keepsOperands"/>, no
    /// operand of a <c>??</c> becomes text.
    /// </summary>
    private OverloadResolution ResolveOverloadByTrials(
        SeparatedList<Argument> arguments,
        Candidates candidates,
        BindingContext context,
        bool keepsOperands)
    {
        List<BindingContext> contexts = [];
        var ownTypeTrials = BindInOrder(arguments, context, (argument, _, afterOthers) =>
        {
            contexts.Add(afterOthers);
            return BindInTrial(argument, ExpressionUse.Value with { KeepsOperands = keepsOperands && IsFlexible(argument) }, afterOthers);
        });
        List<BoundExpression> boundWithOwnTypes = [.. ownTypeTrials.Select(static trial => trial.Bound)];

        return ResolveOverload(
            candidates, arguments, boundWithOwnTypes, [.. ownTypeTrials.Select(static trial => (IReadOnlyList<TypeSymbol>)[.. ValueTypes(trial.Value)])],
            (i, type) => IsFlexible(arguments[i]) ? ConvertsInTrial(arguments[i], type, keepsOperands, contexts[i]) : CanConvert(boundWithOwnTypes[i], type),
            argument => HasNoTypeOfItsOwn(ownTypeTrials[argument].Value));
    }

    /// <summary>
    /// Gets whether <paramref name="argument"/>, a flexible one in <paramref name="context"/>, converts to <paramref name="type"/>. Bound
    /// against a type, a conditional takes it, and converts each branch to it; the type fits only when every branch converts. A conditional
    /// that fails to bind for another reason fits every type, as an erroneous argument does. One that is, or ends in, a member of the
    /// expected type fits only a type that has the member. If <paramref name="keepsOperands"/>, no operand of a <c>??</c> becomes text.
    /// </summary>
    private bool ConvertsInTrial(Argument argument, TypeSymbol type, bool keepsOperands, BindingContext context)
    {
        var trial = BindInTrial(argument, ExpressionUse.Expecting(type) with { KeepsOperands = keepsOperands }, context).Value;
        return !LacksImplicitMember(trial, type, context.Scope) && (trial.Type == TypeSymbol.Error || CanSettle(trial, type));
    }

    /// <summary>
    /// Finds which of <paramref name="arguments"/>, whose first one is in <paramref name="context"/>, have no type only because it is not known
    /// what type they are, or end in, a member of, and gets the context of each of those, and <see langword="null"/> for any other. Branches
    /// that do not unify have no type either, but that is an error where nothing says which type they convert to.
    /// </summary>
    private List<BindingContext?> FindContextsOfUntyped(SeparatedList<Argument> arguments, BindingContext context)
        => BindInOrder(arguments, context, (argument, _, afterOthers) => argument.Ampersand is null && EndsInImplicitMember(argument.Expression)
            && HasNoTypeOfItsOwn(BindInTrial(argument, ExpressionUse.Value, afterOthers).Value) ? afterOthers : null);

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
        => function.Intrinsic == Intrinsic.Print ? new NullableTypeSymbol(parameter.Type)
            : function is MetadataFunction { DeclaringType: var declaring } ? TypeTakenBy(declaring, parameter.Type)
            : parameter.Type;

    /// <summary>
    /// Gets the type that a value converts to when a member of <paramref name="declaring"/> takes it as one of type
    /// <paramref name="type"/>, in an argument or an assignment. In a Silk library, that is <paramref name="type"/> itself.
    /// </summary>
    private static TypeSymbol TypeTakenBy(MetadataTypeSymbol declaring, TypeSymbol type) => type switch
    {
        _ when declaring.Assembly.IsSilk => type,
        ArrayTypeSymbol array => array.ForArgument,
        NullableTypeSymbol { UnderlyingType: ArrayTypeSymbol array } => new NullableTypeSymbol(array.ForArgument),
        _ => type,
    };

    /// <summary>
    /// Gets how each argument is used: converted to the type of the parameter of
    /// <paramref name="function"/> it fills, or taking its own type when it fills that of <c>Print</c>, which has
    /// the type <c>Any</c> only to accept every value. One that fills none is reported, and its type is not known.
    /// The arguments use the parameter names of <paramref name="namedBy"/>.
    /// </summary>
    private static ExpressionUse[] ArgumentUses(FunctionSymbol function, FunctionSymbol namedBy, SeparatedList<Argument> arguments)
    {
        var parameterForArgument = ArgumentMapping.Map(namedBy.Parameters, ArgumentNames(arguments)).ParameterForArgument;
        return [.. arguments.Select((_, i) => i < parameterForArgument.Length && parameterForArgument[i] >= 0
            ? UseFor(function.Parameters[parameterForArgument[i]])
            : ExpressionUse.Expecting(TypeSymbol.Error))];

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
            ? BindFlexible(argument.Expression, context.IsInArgument ? context : context with { IsInArgument = true }, use)
            : new SettledValue(BindChangedArgument(argument, context));

    /// <summary>
    /// Gets whether an argument is a conditional, a <c>??</c> or a member of the expected type, whose type depends on the
    /// parameter it fills. One marked with <c>&amp;</c> is an error whatever its type is.
    /// </summary>
    private static bool IsFlexible(Argument argument)
        => argument.Ampersand is null
            && (WithoutParentheses(argument.Expression) is IfExpression or WhenExpression or TernaryExpression or TryExpression or BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing }
                || EndsInImplicitMember(argument.Expression));

    /// <summary>
    /// Binds an argument in a trial, used as <paramref name="use"/> says, once per argument
    /// and use: an argument binds the same wherever it is bound from, because those before it prove the same in a trial, where
    /// one may have no type yet, as in the binding that is kept.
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
    /// argument converts to implicitly, or, if it is marked with <c>&amp;</c>, matches exactly.
    /// An erroneous argument fits a parameter of any type. Its <c>&amp;</c>, or the absence of it, must fit too, unless
    /// that leaves no level with an applicable candidate. Among that level's applicable candidates, the call refers to the
    /// one more specific than every other (see <see cref="IsMoreSpecific"/>). Those of an interface come
    /// after those of the interfaces that extend it (see <see cref="WithoutExtended"/>).
    /// When several are equally specific, those that fill no parameter from a default are
    /// preferred, and then those that take arguments by value and not through an <c>in</c> or
    /// <c>ref readonly</c> parameter. When that leaves several, the choice is made again, and a <c>T?</c>
    /// then also counts as more specific than a supertype of <c>T</c>. The call refers to the only one left,
    /// or is ambiguous between those left, whatever outer levels hold.
    /// </summary>
    /// <remarks>
    /// When no level has an applicable candidate, a name with a single candidate selects
    /// it, and so does a call that fits exactly one candidate by arity and names, so the
    /// call reports its argument problems against that function. A tie that an erroneous
    /// argument, or an unsupported parameter modifier, may cause is not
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

        // An argument marked with '&' fits only a 'ref' or 'out' parameter, and any other argument only the others.
        bool FitsByMarker(Fit fit, int argument) => arguments[argument].Ampersand is not null == fit.ParameterFor(argument).TakesVariable;

        // An erroneous argument fits all parameters alike.
        bool Accepts(Fit fit, int argument)
        {
            if (!FitsByMarker(fit, argument))
                return IsErroneous(argument);

            var parameter = fit.ParameterFor(argument);
            return parameter.TakesVariable
                ? FindMismatch(boundArguments[argument], parameter) is null
                : argumentConvertsTo(argument, ArgumentType(fit.Function, parameter));
        }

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
        var ignoresMarkers = innermostApplicable is null && indices.Any(IsErroneous);
        if (ignoresMarkers)
            innermostApplicable = InnermostApplicable(AcceptsAll);
        if (innermostApplicable is { } applicable)
        {
            // That a 'T?' is closer than a supertype of 'T' decides only a call that is ambiguous without it.
            var chosen = ChooseMostSpecific(applicable, boundArguments, hasNoTypeOfItsOwn, candidates);
            if (chosen is { Function: null, FollowsFromErrors: false })
                chosen = ChooseMostSpecific(applicable, boundArguments, hasNoTypeOfItsOwn, candidates, comparesUnderlyingTypes: true);

            // No valid argument with these markers fits any of the candidates, so none makes the call ambiguous between them.
            if (ignoresMarkers && chosen.Function is null)
                chosen = chosen with { FollowsFromErrors = true };

            // When only one candidate fits by arity and names, there is no choice.
            return chosen with
            {
                DependsOnUnknownTypes = fittingByLevel.Sum(static fits => fits.Count) > 1
                    && DependsOnUnknownTypes(applicable, chosen, valueTypes),
            };
        }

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
                fitting, boundArguments, Accepts, i => hasNoTypeOfItsOwn(i) && !EndsInImplicitMember(arguments[i].Expression)))
            {
                NotesOnUnannotated =
                [
                    .. indices
                        .Where(argument => fitting.Exists(fit => !Accepts(fit, argument) && indices.All(i => Accepts(fit, i) || WouldAccept(fit, i))))
                        .SelectMany(argument => NotesOnUnannotated(boundArguments[argument]))
                        .Distinct(),
                ],
            };

        // Gets whether a candidate would take an argument if the .NET member that it comes from said that nothing is null.
        bool WouldAccept(Fit fit, int argument)
        {
            if (!FitsByMarker(fit, argument) || NotesOnUnannotated(boundArguments[argument]).IsEmpty)
                return false;

            var parameter = fit.ParameterFor(argument);
            return AsEachType(boundArguments[argument]).Select(static typed => WithoutNulls(typed.Type.NonNullable))
                .Any(type => parameter.TakesVariable ? IsExactType(type, parameter.Type) : IsImplicitConversion(type, ArgumentType(fit.Function, parameter)));
        }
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

        List<FunctionSymbol> methods = function.Visibility == Visibility.Private || IsStatic(function) || function is MetadataFunction { Hiders.IsEmpty: false }
            ? []
            : [.. candidates.InterfaceMembers.Where(member => AreOneMethod(member, function))];
        if (candidates.IsSuper && methods.Exists(static member => !member.IsAbstract))
            methods.RemoveAll(static member => member.IsAbstract);
        return methods.Count > 0 ? methods : [function];
    }

    /// <summary>
    /// Chooses among <paramref name="applicable"/>, the candidates of one level that accept the arguments (see
    /// <see cref="ResolveOverload"/>). If <paramref name="comparesUnderlyingTypes"/>, a <c>T?</c> also counts as more specific than
    /// a supertype of <c>T</c> (see <see cref="IsMoreSpecific"/>).
    /// </summary>
    private OverloadResolution ChooseMostSpecific(
        List<Fit> applicable,
        IReadOnlyList<BoundExpression> boundArguments,
        Func<int, bool> hasNoTypeOfItsOwn,
        Candidates candidates,
        bool comparesUnderlyingTypes = false)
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
            return OverloadResolution.Of(best[0]);

        // A tie an earlier error may cause is left unbroken: fixing that error could make
        // any of the tied candidates, with or without defaults, the right one.
        if (IsAmbiguityFromErrors(best, boundArguments, hasNoTypeOfItsOwn))
            return new(null, [.. best.Select(static fit => fit.Function)], FollowsFromErrors: true);

        // On a tie, the candidates that fill no parameter from a default win.
        if (unbeaten.Exists(static fit => !fit.FillsFromADefault))
            best = best.FindAll(static fit => !fit.FillsFromADefault);

        // Of those left, one that takes a value wins over one that takes a reference to a variable.
        best = best.FindAll(fit => !best.Exists(other => unbeaten.Contains(other) && TakesMoreByValue(other, fit, boundArguments.Count)));

        if (best.Count == 1)
            return OverloadResolution.Of(best[0]);

        // Declarations of one method are separate candidates where the type of none fits all the others. The names can leave
        // some whose types do fit, unless those of one put the arguments in other places than those of another.
        if (!best[0].FillsFromADefault
            && best.TrueForAll(fit => fit.HasSamePlacesAs(best[0]))
            && FindOneForAll([.. best.Select(static fit => fit.Function)], candidates.IsSuper) is { } one)
        {
            return OverloadResolution.Of(best.Find(fit => fit.Function == one));
        }

        // A call that fits one method by the names or default values of several declarations is ambiguous between these.
        ImmutableArray<FunctionSymbol> functions = DeclarationsBy(static fit => fit.Function);
        if (best[0].FillsFromADefault && DeclarationsBy(static fit => fit.DefaultsFrom) is { Length: > 1 } withDefaults && AreOfSeveralInterfaces(withDefaults))
            return new(null, withDefaults, NamedBy: best[0].NamedBy);
        if (functions.Length == 1)
            functions = DeclarationsBy(static fit => fit.NamedBy);
        return new(null, functions, NamedBy: best[0].NamedBy);

        bool IsCloser(Fit first, Fit second) => IsMoreSpecific(first, second, boundArguments, hasNoTypeOfItsOwn, candidates, comparesUnderlyingTypes);

        // Where each candidate is less specific than another, some are so in a circle. Leaves out those that are only below one.
        List<Fit> WithoutLeastSpecific(List<Fit> fits)
        {
            var others = fits.FindAll(fit => fits.Exists(other => IsCloser(fit, other)));
            return others.Count == fits.Count ? fits : WithoutLeastSpecific(others);
        }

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
    /// there are no others. A call on <c>super</c> uses only the function, and so does one of declarations that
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
        Func<Fit, int, bool> accepts,
        Func<int, bool> hasIncompatibleBranches)
    {
        bool IsReportedOnItsOwn(int i) => arguments[i].Type == TypeSymbol.Unit || hasIncompatibleBranches(i);

        var indices = Enumerable.Range(0, arguments.Count);
        return indices.Any(IsReportedOnItsOwn)
            && fitting.Any(fit => indices.All(i => IsReportedOnItsOwn(i) || accepts(fit, i)));
    }

    /// <summary>
    /// Gets whether an ambiguity between <paramref name="tied"/> may follow from an error
    /// already reported: some argument failed to bind, and the tied candidates' parameter
    /// types there differ. Fixing that error could then make it match one of them exactly. An
    /// argument without a type of its own is not an error: it fits each tied candidate.
    /// A tie between candidates whose <c>vararg</c> parameters differ also counts as
    /// following from an error: that modifier is reported as not yet supported, and could
    /// decide the call.
    /// </summary>
    private static bool IsAmbiguityFromErrors(List<Fit> tied, IReadOnlyList<BoundExpression> arguments, Func<int, bool> hasNoTypeOfItsOwn)
        => tied.Skip(1).Any(fit => !HaveSameVarargParameters(tied[0].Function, fit.Function))
        || Enumerable.Range(0, arguments.Count).Any(i =>
            arguments[i].Type == TypeSymbol.Error && !hasNoTypeOfItsOwn(i) && tied.Exists(fit => fit.ParameterTypeFor(i) != tied[0].ParameterTypeFor(i)));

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
    /// Gets whether <paramref name="first"/> is more specific than <paramref name="second"/>
    /// for these arguments, parameter by parameter. No argument may fit its parameter in <paramref name="second"/> better than in
    /// <paramref name="first"/>, and at least one must fit better in <paramref name="first"/>.
    /// </summary>
    /// <param name="first">The candidate that may be more specific.</param>
    /// <param name="second">The candidate it is compared with.</param>
    /// <param name="arguments">The arguments bound with their own types.</param>
    /// <param name="hasNoTypeOfItsOwn">Gets whether an argument, by index, has no type of its own though it has no error either.</param>
    /// <param name="candidates">The candidates of the call.</param>
    /// <param name="comparesUnderlyingTypes">
    /// Whether an argument that fits neither parameter better otherwise fits one of type <c>T?</c> better than one whose type is a
    /// supertype of <c>T</c>, to which <c>T?</c> does not convert.
    /// </param>
    private bool IsMoreSpecific(
        Fit first,
        Fit second,
        IReadOnlyList<BoundExpression> arguments,
        Func<int, bool> hasNoTypeOfItsOwn,
        Candidates candidates,
        bool comparesUnderlyingTypes)
    {
        // Between two methods that .NET cannot tell apart, only what they say about null can choose. Between two of another language it
        // does not.
        var comparesNulls = HaveSameDotNetSignature(first.Function, second.Function)
            && !HaveSameSignature(first.Function, second.Function)
            && !(IsDeclaredInOtherLanguage(first.Function) && IsDeclaredInOtherLanguage(second.Function));
        var better = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var type = hasNoTypeOfItsOwn(i) ? null : WithoutElementNullability(arguments[i].Type);

            // An erroneous argument fits all parameters alike.
            if (type == TypeSymbol.Error)
                continue;

            var (firstType, secondType) = (TypeToCompare(first, i, type), TypeToCompare(second, i, type));
            if (FitsBetter(type, secondType, firstType))
                return false;

            var fitsBetter = FitsBetter(type, firstType, secondType);
            better |= fitsBetter;

            // Of two types that a smart-cast value has, neither of which converts to the other, the first in their order counts.
            var (firstRank, secondRank) = (RankOf(arguments[i], firstType), RankOf(arguments[i], secondType));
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
                || comparesNulls
                || !IsOfDotNet(fit.Function) && !InterfaceMethodsFor(fit.Function, candidates).Exists(IsOfDotNet))
            {
                return type;
            }

            return argumentType?.NonNullable == withoutNull ? argumentType : new NullableTypeSymbol(withoutNull);
        }

        bool IsDeclaredInOtherLanguage(FunctionSymbol function)
            => InterfaceMethodsFor(function, candidates) is { Count: > 0 } declarations ? declarations.TrueForAll(IsOfOtherLanguage) : IsOfOtherLanguage(function);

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
    /// Reports a call that no overload accepts, with a note at every candidate, or one
    /// ambiguous between several equally specific overloads, with a note at each of them.
    /// </summary>
    /// <param name="name">Where the call names the function.</param>
    /// <param name="candidates">Every candidate, of which there is at least one.</param>
    /// <param name="resolution">The failed choice among them.</param>
    /// <param name="scope">The scope of the call.</param>
    private void ReportOverloadResolutionFailure(TextSpan name, Candidates candidates, OverloadResolution resolution, Scope scope)
    {
        var best = resolution.Best;

        // Overloads share a name, but .NET ones that are inherited have different types.
        ImmutableArray<FunctionSymbol> all = [.. candidates.Levels.SelectMany(static level => level)];
        var displayName = all[0].DisplayName;
        if (best.IsEmpty)
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoMatchingOverload, name, [.. CandidateNotes(all, name), .. resolution.NotesOnUnannotated ?? []], displayName);
        else if (AreOfSeveralInterfaces(best))
        {
            if (candidates is { IsSuper: true, CalledOn: { } type })
                ReportAmbiguousSuper(type, best[0].Name, best, name, UseSite.Of(type, isStatic: false, scope));
            else
            {
                // The type of one of them can fit that of another, but not that of a third.
                var (first, second) = best
                    .SelectMany(one => best.Select(other => (First: one, Second: other)))
                    .FirstOrDefault(pair => HaveAmbiguousTypes(pair.First, pair.Second), (First: best[0], Second: best[1]));
                ReportAmbiguousMember(first, second, name, scope);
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
        => $"{NameOf(function, typeNames)}{ParametersWithNames(function, typeNames)}";

    private static string ParametersWithNames(FunctionSymbol function, TypeNames typeNames)
        => $"({string.Join(", ", function.Parameters.Select(p => $"{VarargPrefix(p)}{p.Name}: {ReferencePrefix(p)}{typeNames.Of(p.Type)}"))})";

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
        /// several of them (see <see cref="InterfaceMethodsOf"/> and <see cref="WithOneForSeveralInterfaces"/>).
        /// </summary>
        public ImmutableArray<FunctionSymbol> InterfaceMembers { get; init; } = [];

        /// <summary>
        /// Gets the candidates that a smart-cast value has through each other type, which count where those before them do not
        /// accept the arguments, with the value as one of that type.
        /// </summary>
        public IReadOnlyList<(BoundExpression Receiver, Candidates Candidates)> OnOtherTypes { get; init; } = [];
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
    /// ambiguity left by an erroneous argument, or by an unsupported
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
    /// Whether the selected overload, or <paramref name="Unusable"/>, accepts the arguments. An overload that does
    /// not is selected only so that the call reports its argument problems against it.
    /// </param>
    /// <param name="DependsOnUnknownTypes">
    /// Whether the choice relies on supertypes that have been reported and are not known. Nothing more is then
    /// reported about the call.
    /// </param>
    /// <param name="NamedBy">
    /// The declaration whose parameter names the arguments use, or <see langword="null"/> if it is <paramref name="Function"/>.
    /// It is another one where several interfaces declare the method.
    /// </param>
    /// <param name="Defaults"><inheritdoc cref="Fit" path="/param[@name='Defaults']"/></param>
    private readonly record struct OverloadResolution(
        FunctionSymbol? Function,
        ImmutableArray<FunctionSymbol> Best,
        bool FollowsFromErrors = false,
        MetadataFunction? Unusable = null,
        FunctionSymbol? Hider = null,
        bool IsApplicable = true,
        bool DependsOnUnknownTypes = false,
        FunctionSymbol? NamedBy = null,
        FunctionSymbol? Defaults = null)
    {
        /// <summary>
        /// Gets, when no candidate accepts the arguments but one would if .NET members without annotations gave no null, a note at
        /// each argument that comes from one of these.
        /// </summary>
        public IReadOnlyList<DiagnosticNote>? NotesOnUnannotated { get; init; }

        /// <summary>Gets the choice of <paramref name="fit"/>.</summary>
        public static OverloadResolution Of(Fit fit) => new(fit.Function, [fit.Function], NamedBy: fit.NamedBy, Defaults: fit.Defaults);

        /// <summary>
        /// Gets which of <see cref="Candidates.OnOtherTypes"/> were chosen from, or <see langword="null"/> for the candidates themselves.
        /// </summary>
        public (BoundExpression Receiver, Candidates Candidates)? On { get; init; }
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
