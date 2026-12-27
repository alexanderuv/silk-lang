using System.Collections.Immutable;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// Smart casts (section 7.3): a variable that cannot change is read as a value of the type that tests have proved for it. What
/// is proved at a position is in its <see cref="BindingContext.SmartCasts"/>.
/// </summary>
internal sealed partial class Binder
{
    // What holds after each condition bound so far that tests a variable. It is kept by the syntax, so that a test still counts
    // where another part of the condition has an error.
    private readonly Dictionary<Expression, ConditionOutcomes> _conditionOutcomes = [];

    /// <summary>
    /// Gets the context of code that runs only where <paramref name="condition"/>, bound in <paramref name="context"/>, was
    /// <paramref name="outcome"/>.
    /// </summary>
    private BindingContext After(Expression condition, bool outcome, BindingContext context)
        => _conditionOutcomes.TryGetValue(WithoutParentheses(condition), out var outcomes)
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
        RecordTest(syntax, value, isEqual ? null : present, isEqual ? present : null, context);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, a test of <paramref name="value"/> for <paramref name="type"/>, proves. A test for
    /// a type that is not known, or that the value never has, has been reported. The type of the value is then not known
    /// either, so that its uses report nothing more.
    /// </summary>
    private void RecordTypeTest(IsExpression syntax, BoundExpression value, TypeSymbol type, BindingContext context)
    {
        // Null is of every nullable type, so a value that is not of one is not null.
        var otherwise = WithoutParentheses(syntax.Type) is NullableTypeSyntax ? value.Type.NonNullable : null;
        RecordTest(syntax, value, syntax.IsNegated ? otherwise : type, syntax.IsNegated ? type : otherwise, context);
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, a test of <paramref name="value"/>, proves one type for the value if it is true
    /// and another if it is false, or nothing where the type is <see langword="null"/>. Only a variable that cannot change
    /// keeps what is proved for it (rules 7.12 and 7.13).
    /// </summary>
    private void RecordTest(Expression syntax, BoundExpression value, TypeSymbol? whenTrue, TypeSymbol? whenFalse, BindingContext context)
    {
        var read = WithoutSmartCast(value);
        ValueSymbol? variable = read switch
        {
            BoundVariableExpression { Variable: var local } => local,
            BoundParameterExpression { Parameter: var parameter } => parameter,
            _ => null,
        };
        // A test of 'x!!' is none of 'x' (rule 7.12.1).
        if (variable is null || !IsStable(variable) || value.Syntax != read.Syntax)
            return;

        var smartCasts = context.SmartCasts;
        ImmutableArray<TypeSymbol> known = smartCasts.TypesOf(variable) is { IsEmpty: false } proved ? proved : [read.Type];
        _conditionOutcomes[syntax] = new(With(whenTrue), With(whenFalse));

        SmartCasts With(TypeSymbol? type) => type is null || Proves(known, type) ? smartCasts : smartCasts.With(variable, known.Add(type));
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> is a variable that cannot change (rule 7.12).
    /// </summary>
    private static bool IsStable(ValueSymbol value) => value is VariableSymbol { IsMutable: false } or ParameterSymbol { ReferenceKind: ReferenceKind.None };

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
    /// ran: the types that a test on one path names, or that the variable has if it is not null, as far as both prove them (rule 7.12.1).
    /// </summary>
    private SmartCasts Join(SmartCasts left, SmartCasts right)
    {
        if (left == right)
            return left;

        var joined = left.WithUnknown(right.UnknownNames);
        foreach (var variable in left.Variables)
        {
            var (types, others) = (left.TypesOf(variable), right.TypesOf(variable));
            if (types == others)
                continue;

            ImmutableArray<TypeSymbol> common = [.. types.Insert(1, types[0].NonNullable).Concat(others).Distinct().Where(type => Proves(types, type) && Proves(others, type))];
            joined = joined.With(variable, common);
        }

        return joined;
    }

    /// <summary>
    /// Gets what is proved after two parts that both ran, each after what proved <paramref name="before"/>: everything that
    /// either of them proves.
    /// </summary>
    private static SmartCasts Both(SmartCasts left, SmartCasts right, SmartCasts before)
        => left == before ? right
            : right == before ? left
            : right.Variables.Aggregate(left.WithUnknown(right.UnknownNames), (both, variable) => both.With(variable, [.. left.TypesOf(variable).Union(right.TypesOf(variable))]));

    /// <summary>
    /// Returns <paramref name="read"/>, a read of <paramref name="variable"/>, as a value of the type that is proved for it.
    /// </summary>
    private BoundExpression SmartCast(Expression syntax, BoundExpression read, ValueSymbol variable, BindingContext context)
    {
        var type = SmartCastType(variable, read.Type, context);
        return type == read.Type ? read
            : type == TypeSymbol.Error ? new BoundErrorExpression(syntax)
            : new BoundCastExpression(syntax, read, type);
    }

    /// <summary>
    /// Gets the type that <paramref name="variable"/>, declared with <paramref name="declared"/>, has at
    /// <paramref name="context"/>: the one that derives from the others, without the <c>?</c> if one of them has none. A type
    /// that is not related to those before it does not count yet, as the value would need the members of both (rule 7.12.2). It
    /// is the error type if code with an error may have tested the variable.
    /// </summary>
    private TypeSymbol SmartCastType(ValueSymbol variable, TypeSymbol declared, BindingContext context)
    {
        if (context.SmartCasts.UnknownNames.Contains(variable.Name) && IsStable(variable))
            return TypeSymbol.Error;

        var type = declared.NonNullable;
        var mayBeNull = declared is NullableTypeSymbol;
        foreach (var proved in context.SmartCasts.TypesOf(variable))
        {
            if (proved == TypeSymbol.Error)
                return proved;

            mayBeNull &= proved is NullableTypeSymbol;
            // Nothing derives from a value type.
            if (!type.IsValueType && DerivesFrom(proved, type))
                type = proved.NonNullable;
        }

        return mayBeNull ? MadeNullable(type) : type;
    }

    /// <summary>
    /// Gets the read of the variable itself, with its declared type, that <paramref name="value"/> is a smart cast of, or
    /// <paramref name="value"/> if it is none.
    /// </summary>
    private static BoundExpression WithoutSmartCast(BoundExpression value) => value is BoundCastExpression { Kind: CastKind.Known } cast ? cast.Operand : value;

    /// <summary>
    /// Gets the variable that <paramref name="value"/> is a smart cast of, or <c>!!</c> of one, as a value of its declared type
    /// that is known not to be null as well, or <see langword="null"/> if there is no smart cast. The value has the members of
    /// both types (rule 7.12.2), and one that its class has only for an interface (rule 4.10.6) can be used only through the
    /// declared type.
    /// </summary>
    private static BoundExpression? AsDeclared(BoundExpression value) => value switch
    {
        BoundNotNullExpression { Operand: BoundCastExpression { Kind: CastKind.Known, Operand: var read } } check => new BoundNotNullExpression(check.Syntax, read),
        BoundCastExpression { Kind: CastKind.Known, Type: not NullableTypeSymbol, Operand: { Type: NullableTypeSymbol { UnderlyingType: var declared } } read } cast
            => new BoundCastExpression(cast.Syntax, read, declared),
        BoundCastExpression { Kind: CastKind.Known, Operand: var read } => read,
        _ => null,
    };

    /// <summary>
    /// Returns <paramref name="value"/>, or its variable <see cref="AsDeclared">as declared</see> if only an object of that type
    /// has the member <paramref name="name"/>.
    /// </summary>
    private BoundExpression WithMember(BoundExpression value, string name, Scope scope)
    {
        return AsDeclared(value) is { } declared && !HasMember(value) && HasMember(declared) ? declared : value;

        bool HasMember(BoundExpression receiver) => HasMemberOfObject(NamedTypeOf(receiver.Type.NonNullable), name, scope);
    }

    /// <summary>
    /// Converts <paramref name="value"/> to a nullable type if a smart cast has proved that it is not null. The operators for
    /// null then still take it. The warning that they are not needed (rule 7.11.1) is not yet given.
    /// </summary>
    /// <param name="value">The operand.</param>
    /// <param name="memberName">The member after a <c>?.</c>, or <see langword="null"/> for another operator.</param>
    /// <param name="scope">The scope of the operator.</param>
    private BoundExpression ForNullOperator(BoundExpression value, string? memberName, Scope scope)
    {
        if (WithoutSmartCast(value) == value)
            return value;

        var used = memberName is null ? value : WithMember(value, memberName, scope);
        return used.Type is NullableTypeSymbol ? used : new BoundConversionExpression(used, MadeNullable(used.Type));
    }

    /// <summary>
    /// What is proved after a condition.
    /// </summary>
    /// <param name="WhenTrue">What is proved where it was true.</param>
    /// <param name="WhenFalse">What is proved where it was false.</param>
    private readonly record struct ConditionOutcomes(SmartCasts WhenTrue, SmartCasts WhenFalse);
}
