using System.Collections.Immutable;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// Smart casts (section 7.3): a value that cannot change is read as one of the type that tests have proved for it. What
/// is proved at a position is in its <see cref="BindingContext.SmartCasts"/>.
/// </summary>
internal sealed partial class Binder
{
    // What holds after each condition bound so far that tests such a value. It is kept by the syntax, so that a test still counts
    // where another part of the condition has an error.
    private readonly Dictionary<SyntaxNode, ConditionOutcomes> _conditionOutcomes = [];

    // What the locals hold that the subjects of a 'when' are stored in, where that cannot change: a test of the one is a test of the other.
    private readonly Dictionary<VariableSymbol, StableValue> _subjectValues = [];

    /// <summary>
    /// Gets the context of code that runs only where <paramref name="condition"/>, bound in <paramref name="context"/>, was
    /// <paramref name="outcome"/>.
    /// </summary>
    private BindingContext After(SyntaxNode condition, bool outcome, BindingContext context)
        => _conditionOutcomes.TryGetValue(condition is Expression expression ? WithoutParentheses(expression) : condition, out var outcomes)
            ? context with { SmartCasts = outcome ? outcomes.WhenTrue : outcomes.WhenFalse }
            : After(condition, context);

    /// <summary>
    /// Records that <paramref name="negation"/>, the <c>!</c> of <paramref name="operand"/>, proves the opposite.
    /// </summary>
    private void RecordNegation(UnaryExpression negation, Expression operand)
    {
        if (_conditionOutcomes.TryGetValue(WithoutParentheses(operand), out var outcomes))
            _conditionOutcomes[negation] = new(outcomes.WhenFalse, outcomes.WhenTrue);
    }

    /// <summary>
    /// Binds the operands of <c>&amp;&amp;</c> or <c>||</c>. The right one runs only if the left one does not decide the result,
    /// and what the left one proves then holds in it.
    /// </summary>
    private (BoundExpression Left, BoundExpression Right) BindLogicalOperands(BinaryExpression syntax, BindingContext context)
    {
        var isAnd = syntax.Operator.Kind == BinaryOperatorKind.And;
        var left = BindExpression(syntax.Left, context);
        var afterLeft = After(syntax.Left, isAnd, context);
        var right = BindExpression(syntax.Right, afterLeft);

        // One result needs both operands, and either of them is enough for the other.
        var both = After(syntax.Right, isAnd, afterLeft).SmartCasts;
        var either = Join(After(syntax.Left, !isAnd, context).SmartCasts, After(syntax.Right, !isAnd, afterLeft).SmartCasts);
        _conditionOutcomes[syntax] = isAnd ? new(both, either) : new(either, both);
        return (left, right);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, an equality of <paramref name="left"/> and <paramref name="right"/>, proves if one
    /// of them is <c>null</c>.
    /// </summary>
    private void RecordComparison(BinaryExpression syntax, BoundExpression left, BoundExpression right, BindingContext context)
    {
        if (left.Type != TypeSymbol.Null && right.Type != TypeSymbol.Null)
            return;

        var value = left.Type == TypeSymbol.Null ? right : left;
        var isEqual = syntax.Operator.Kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals;
        var present = value.Type.NonNullable;
        RecordTest(syntax, value == left ? syntax.Left : syntax.Right, value, isEqual ? null : present, isEqual ? present : null, context);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, a test of <paramref name="value"/> with <c>is</c>, or <c>!is</c> if it
    /// <paramref name="isNegated"/>, for <paramref name="type"/>, which <paramref name="typeSyntax"/> names, proves. A test for
    /// a type that is not known, or that the value never has, has been reported. The type of the value is then not known
    /// either, so that its uses report nothing more.
    /// </summary>
    private void RecordTypeTest(SyntaxNode syntax, BoundExpression value, bool isNegated, TypeSyntax typeSyntax, TypeSymbol type, BindingContext context)
    {
        // Null is of every nullable type, so a value that is not of one is not null.
        var otherwise = WithoutParentheses(typeSyntax) is NullableTypeSyntax ? value.Type.NonNullable : null;
        RecordTest(syntax, (syntax as IsExpression)?.Expression, value, isNegated ? otherwise : type, isNegated ? type : otherwise, context);
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, a test of <paramref name="value"/>, which <paramref name="tested"/> is bound to
    /// unless it is the subject of a <c>when</c>, proves one type for the value if it is true and another if it is false, or
    /// nothing where the type is <see langword="null"/>. Only a value that cannot change keeps what is proved for it (rules 7.12 to 7.15).
    /// </summary>
    private void RecordTest(
        SyntaxNode syntax, Expression? tested, BoundExpression value, TypeSymbol? whenTrue, TypeSymbol? whenFalse, BindingContext context)
    {
        // The operands have run, and what they prove holds as well.
        if (FindTested(tested, value, After(EndOfParts(syntax, context), context)) is { } found)
            _conditionOutcomes[syntax] = new(found.With(whenTrue), found.With(whenFalse));
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, an <c>x!!</c> or <c>x as T</c>, proves <paramref name="type"/> for
    /// <paramref name="value"/>, which <paramref name="asserted"/> is bound to, once it completes (rule 7.12.1).
    /// </summary>
    private void RecordAssertion(Expression syntax, Expression asserted, BoundExpression value, TypeSymbol type, BindingContext context)
        => RecordTest(syntax, asserted, value, type, type, context);

    /// <summary>
    /// Finds what is known at <paramref name="context"/> about <paramref name="value"/>, which <paramref name="tested"/> is bound
    /// to, or returns <see langword="null"/> if it may change.
    /// </summary>
    private TestedValue? FindTested(Expression? tested, BoundExpression value, BindingContext context)
    {
        if (FindTestedValue(tested, value, context) is not { } stable)
            return null;

        return new(context.SmartCasts, stable, context.SmartCasts.TypesOf(stable) is { IsEmpty: false } proved ? proved : [WithoutSmartCast(value).Type]);
    }

    /// <summary>
    /// Finds the value that a test of <paramref name="value"/>, which <paramref name="tested"/> is bound to, says something about, or
    /// returns <see langword="null"/> if it is none that keeps what is proved for it. A test of <c>x!!</c> is none of <c>x</c> (rule 7.12.1).
    /// </summary>
    private StableValue? FindTestedValue(Expression? tested, BoundExpression value, BindingContext context)
        => tested is not null && WithoutParentheses(tested) is UnaryExpression { Kind: UnaryOperatorKind.NotNull } ? null : FindStableValue(WithoutSmartCast(value), context);

    /// <summary>
    /// Finds the value that <paramref name="read"/> reads, or returns <see langword="null"/> if another read may give another
    /// one (rule 7.12).
    /// </summary>
    private StableValue? FindStableValue(BoundExpression read, BindingContext context) => read switch
    {
        BoundVariableExpression { Variable: { IsMutable: false } variable } => _subjectValues.GetValueOrDefault(variable) ?? new(variable),
        BoundParameterExpression { Parameter: { ReferenceKind: ReferenceKind.None } parameter } => new(parameter),
        // Nothing can replace a struct before the property that an initializer is for has its value.
        BoundSelfExpression => context is { EnclosingType: StructSymbol } and ({ Function.IsMutating: true } or { IsConstruction: true, InitializerOf: null }) ? null : StableValue.Self,
        BoundCallExpression { Function: AccessorSymbol { Property: var property }, Receiver: var owner } => FindStableProperty(property, owner, context),
        BoundFieldExpression { Field: BackingFieldSymbol { Property: var property }, Receiver: var owner } => FindStableProperty(property, owner, context),
        _ => null,
    };

    /// <summary>
    /// Finds what <see cref="FindStableValue"/> does for <paramref name="property"/> of <paramref name="owner"/>: only a stored
    /// <c>let</c> that nothing else computes is always the same. One of another assembly is no <see cref="PropertySymbol"/>.
    /// </summary>
    private StableValue? FindStableProperty(PropertySymbol property, BoundExpression? owner, BindingContext context)
        => property is not { IsMutable: false, HasBackingField: true, HasCustomAccessor: false, IsOverride: false, CanBeOverridden: false, DeclaringType: not InterfaceSymbol } ? null
            : owner is null ? new(property)
            : FindStableValue(WithoutAssertion(owner), context) is { } stable ? new(property, stable)
            : null;

    /// <summary>
    /// Gets the read that <paramref name="value"/> is, or that it is a smart cast, an <c>!!</c> or an <c>as</c> of: these give the same object.
    /// </summary>
    private static BoundExpression WithoutAssertion(BoundExpression value) => value switch
    {
        BoundNotNullExpression { Operand: var operand } => WithoutAssertion(operand),
        BoundCastExpression { Kind: CastKind.Known or CastKind.Checked, Operand: var operand } => WithoutAssertion(operand),
        // These are the copy that an 'as' makes of a struct, and a value that is made nullable for an '!!'.
        BoundBlockExpression { Syntax: AsExpression, Statements: [], Value: { } copy } => WithoutAssertion(copy),
        BoundConversionExpression { Operand: var operand, Type: var type } when operand.Type.NonNullable == type.NonNullable => WithoutAssertion(operand),
        _ => value,
    };

    /// <summary>
    /// Gets whether a value that has all of <paramref name="types"/> has <paramref name="type"/> too. One of a type that is not
    /// known may have any.
    /// </summary>
    private bool Proves(ImmutableArray<TypeSymbol> types, TypeSymbol type)
        => types.Contains(type)
            || types.Contains(TypeSymbol.Error)
            || type != TypeSymbol.Error
                && (type is NullableTypeSymbol || types.Any(static known => known is not NullableTypeSymbol))
                && types.Any(known => DerivesFrom(known, type));

    /// <summary>
    /// Gets whether every value of <paramref name="type"/> has <paramref name="supertype"/>, whether they may be null or not.
    /// </summary>
    private bool DerivesFrom(TypeSymbol type, TypeSymbol supertype)
        => _core.IsSubtype(type.NonNullable, supertype.NonNullable) || MayDeriveFrom(type.NonNullable, supertype.NonNullable);

    /// <summary>
    /// Gets what is proved where the code that proved <paramref name="left"/> or the code that proved <paramref name="right"/>
    /// ran: the types that a test on one path names, or that the value has if it is not null, as far as both prove them (rule 7.12.1).
    /// If the type is not known on one of the paths, it is not known after them, unless nothing is proved for the value on the other.
    /// Types that both name keep their order in <paramref name="right"/>, which for an <c>if</c> without <c>else</c> is that before it.
    /// </summary>
    private SmartCasts Join(SmartCasts left, SmartCasts right)
    {
        if (left == right)
            return left;

        var joined = left.WithUnknown(right.UnknownNames);
        foreach (var value in left.Values)
        {
            var (types, others) = (left.TypesOf(value), right.TypesOf(value));
            if (types == others)
                continue;

            joined = joined.With(value, others.IsEmpty ? [] : [types[0], .. Shared(types[0], types.RemoveAt(0), others.RemoveAt(0))]);
        }

        return joined;

        // A type that was tested for on one path only is not the one tested last.
        IEnumerable<TypeSymbol> Shared(TypeSymbol declared, ImmutableArray<TypeSymbol> types, ImmutableArray<TypeSymbol> others)
            => types.Concat(others).Prepend(declared.NonNullable)
                .Distinct()
                .Where(type => type == declared
                    ? types.Contains(type) && others.Contains(type)
                    : Proves(types.Add(declared), type) && Proves(others.Add(declared), type))
                .OrderBy(type => PlaceOf(type, types) < 0 ? -1 : PlaceOf(type, others));

        static int PlaceOf(TypeSymbol type, ImmutableArray<TypeSymbol> types) 
            => types.Select(static other => other.NonNullable).ToImmutableArray().LastIndexOf(type.NonNullable);
    }

    /// <summary>
    /// Gets what is proved after two parts that both ran, each after what proved <paramref name="before"/>: everything that
    /// either of them proves.
    /// </summary>
    private static SmartCasts Both(SmartCasts left, SmartCasts right, SmartCasts before)
        => left == before ? right
            : right == before ? left
            : right.Values.Aggregate(left.WithUnknown(right.UnknownNames), (both, value) => both.With(value, [.. left.TypesOf(value).Union(right.TypesOf(value))]));

    /// <summary>
    /// Returns <paramref name="read"/> as a value of the type that is proved for what it reads, if that cannot change.
    /// </summary>
    private BoundExpression SmartCast(SyntaxNode syntax, BoundExpression read, BindingContext context)
    {
        if (context.SmartCasts == SmartCasts.None || FindStableValue(read, context) is not { } value)
            return read;

        var types = SmartCastTypes(value, read.Type, context);
        return types is [var only] && only == read.Type ? read
            : types[0] == TypeSymbol.Error ? new BoundErrorExpression(syntax)
            : new BoundCastExpression(syntax, read, types[0]) { OtherTypes = [.. types.Skip(1).Select(static type => type.NonNullable)] };
    }

    /// <summary>
    /// Gets the type that a use of <paramref name="value"/> gives it: the first of its <see cref="SmartCastTypes"/>.
    /// </summary>
    private TypeSymbol SmartCastType(StableValue value, TypeSymbol declared, BindingContext context) => SmartCastTypes(value, declared, context)[0];

    /// <summary>
    /// Gets the types that <paramref name="value"/>, declared with <paramref name="declared"/>, has at <paramref name="context"/>:
    /// first the one that derives from all others, or the one tested last if there is none, and then the others, of which
    /// the one tested last comes first (rule 7.12.2). They have no <c>?</c> if one of them has none. The only one is the
    /// error type if code with an error may have tested the value.
    /// </summary>
    private ImmutableArray<TypeSymbol> SmartCastTypes(StableValue value, TypeSymbol declared, BindingContext context)
    {
        var proved = context.SmartCasts.TypesOf(value);
        if (value.Symbol is { Name: var name } && context.SmartCasts.UnknownNames.Contains(name) || proved.Contains(TypeSymbol.Error))
            return [TypeSymbol.Error];
        var mayBeNull = proved.All(static type => type is NullableTypeSymbol);

        // What may still be a null of a value type can only be tested for that.
        if (proved.IsEmpty || declared.IsValueType && mayBeNull)
            return [declared];

        List<TypeSymbol> types = [.. proved.Reverse().Select(static type => type.NonNullable).Distinct()];

        // Nothing derives from a value type.
        var main = declared.IsValueType ? declared.NonNullable : types.Find(type => types.TrueForAll(other => DerivesFrom(type, other)));
        if (main is not null)
        {
            types.Remove(main);
            types.Insert(0, main);
        }

        return mayBeNull ? [.. types.Select(MadeNullable)] : [.. types];
    }

    /// <summary>
    /// Gets the read itself, with its declared type, that <paramref name="value"/> is a smart cast of, or
    /// <paramref name="value"/> if it is none.
    /// </summary>
    private static BoundExpression WithoutSmartCast(BoundExpression value) => value is BoundCastExpression { Kind: CastKind.Known } cast ? cast.Operand : value;

    /// <summary>
    /// Gets <paramref name="value"/>, and if it is a smart cast, or an <c>!!</c> of one, also the value that is cast as one of each
    /// other type that it has. It has the members of all of them (rule 7.12.2), and one that its class has only for an
    /// interface (rule 4.10.6) can be used only through that.
    /// </summary>
    private static IEnumerable<BoundExpression> AsEachType(BoundExpression value) => value switch
    {
        BoundCastExpression { Kind: CastKind.Known, OtherTypes.IsEmpty: false } cast => cast.OtherTypes.Select(type => CastTo(cast, type)).Prepend(value),
        BoundNotNullExpression { Operand: BoundCastExpression { Kind: CastKind.Known, OtherTypes.IsEmpty: false } cast } check
            => cast.OtherTypes.Select(type => (BoundExpression)new BoundNotNullExpression(check.Syntax, CastTo(cast, type))).Prepend(value),
        _ => [value],
    };

    /// <summary>
    /// Gets those of <see cref="AsEachType"/> whose type the one of <paramref name="value"/> does not derive from, and that itself.
    /// </summary>
    private IEnumerable<BoundExpression> AsEachUnrelatedType(BoundExpression value)
        => AsEachType(value).Where(typed => typed == value || !DerivesFrom(value.Type, typed.Type));

    /// <summary>
    /// Gets <paramref name="value"/> as one of the first type it has that converts to <paramref name="target"/>, or itself if there is none.
    /// </summary>
    private BoundExpression AsConvertible(BoundExpression value, TypeSymbol target)
        => value is BoundCastExpression or BoundNotNullExpression
            ? AsEachType(value).FirstOrDefault(typed => IsImplicitConversion(typed.Type, target)) ?? value
            : value;

    /// <summary>
    /// Gets what <paramref name="cast"/>, a smart cast, reads as one of <paramref name="type"/>, another type that it has.
    /// </summary>
    private static BoundExpression CastTo(BoundCastExpression cast, TypeSymbol type)
    {
        var target = cast.Type is NullableTypeSymbol ? MadeNullable(type) : type;
        return cast.Operand.Type == target ? cast.Operand
            : cast.Operand.Type.IsValueType ? new BoundConversionExpression(cast, target)
            : new BoundCastExpression(cast.Syntax, cast.Operand, target) { OtherTypes = cast.OtherTypes.Replace(type, cast.Type.NonNullable) };
    }

    /// <summary>
    /// Returns <paramref name="copy"/>, a local with the value of <paramref name="value"/>, with the other types that this has.
    /// </summary>
    private static BoundExpression WithTypesOf(BoundExpression value, BoundExpression copy)
        => AsEachType(value).Skip(1).Select(static typed => typed.Type.NonNullable).ToImmutableArray() is { IsEmpty: false } types
            ? new BoundCastExpression(copy.Syntax!, copy, copy.Type) { OtherTypes = types }
            : copy;

    /// <summary>
    /// Returns <paramref name="value"/> as one of the first type it has with a member <paramref name="name"/> that the use can
    /// mean: a method if it <paramref name="isCall"/>, and otherwise a property or field. If there is none, any member of the name counts.
    /// </summary>
    private BoundExpression WithMember(BoundExpression value, string name, Scope scope, bool isCall = false)
    {
        if (value is not (BoundCastExpression or BoundNotNullExpression))
            return value;

        BoundExpression? withOther = null;
        foreach (var typed in AsEachType(value))
        {
            var type = NamedTypeOf(typed.Type.NonNullable);
            if (HasMemberOfObject(type, name, scope) && HasMethodOfObject(type, name, scope) == isCall)
                return typed;
            if (HasMemberOfObject(type, name, scope))
                withOther ??= typed;
        }

        return withOther ?? value;
    }

    /// <summary>
    /// A value that cannot change, where it is tested.
    /// </summary>
    /// <param name="Before">What is proved before the test.</param>
    /// <param name="Value">The value.</param>
    /// <param name="Types">Its declared type, and those that are proved for it.</param>
    private readonly record struct TestedValue(SmartCasts Before, StableValue Value, ImmutableArray<TypeSymbol> Types)
    {
        /// <summary>
        /// Gets what is proved after a test that proves <paramref name="type"/>, or nothing if it is <see langword="null"/>.
        /// </summary>
        /// <remarks>
        /// The type becomes the last one that was tested, also if it was proved before. The declared type stays the first one. A
        /// struct that is not nullable converts to all of its types by being boxed, so nothing is proved for it.
        /// </remarks>
        public SmartCasts With(TypeSymbol? type)
            => type is null || type == Types[^1] || Types.Contains(TypeSymbol.Error)
                || type != TypeSymbol.Error && Types[0] is { IsValueType: true } and not NullableTypeSymbol
                ? Before
                : Before.With(Value, [Types[0], .. Types.Skip(1).Where(other => other != type), type]);
    }

    /// <summary>
    /// What is proved after a condition.
    /// </summary>
    /// <param name="WhenTrue">What is proved where it was true.</param>
    /// <param name="WhenFalse">What is proved where it was false.</param>
    private readonly record struct ConditionOutcomes(SmartCasts WhenTrue, SmartCasts WhenFalse);
}
