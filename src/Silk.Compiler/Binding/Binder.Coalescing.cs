using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The choice <c>a ?? b</c> between a value that may be null and another one (rules 7.6 and 7.7).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds <c>a ?? b</c>, whose operands unify as the branches of a conditional do, with the left one as the value that it
    /// is when it is not null. An expected type applies to both (rule 7.6). For <c>Print</c> they need no common type, as the
    /// branches of a conditional do not (rule 3.12.3).
    /// </summary>
    private FlexibleValue BindCoalesce(BinaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        use = use with { IsValueUsed = true };

        var left = BindFlexible(syntax.Left, context, use with { ExpectedType = use.ExpectedType is { } expected ? MadeNullable(expected) : null });
        var right = BindFlexible(syntax.Right, After(EndsOf(syntax.Left, context).WhenNull, context), use);
        RecordCoalesce(syntax, left, right, context);

        // Where the '??' is rejected, a jump on its right may still leave a loop.
        if (right is SettledValue { Expression: { Type: var type } jump } && type == TypeSymbol.Nothing)
            _conditionals[right.Syntax] = jump;
        if (left.Type != TypeSymbol.Error && right.Type != TypeSymbol.Error && !CheckCoalescedOperands(syntax, left, right))
        {
            // What the conditionals in the operands do still counts, but not whether their branches convert.
            var count = _diagnostics.Count;
            _ = (Settle(left), Settle(right));
            _diagnostics.Truncate(count);
            return new SettledValue(new BoundErrorExpression(syntax));
        }

        var present = new PresentValue(left);
        return new FlexibleCoalesce(syntax, present, right, UnifyBranches(syntax.Operator.Span, "??", [present, right], use));
    }

    /// <summary>
    /// Checks that both operands of <paramref name="syntax"/> have a value and that the left one has a type, or reports why
    /// not. It also warns about a left operand that is never null.
    /// </summary>
    private bool CheckCoalescedOperands(BinaryExpression syntax, FlexibleValue left, FlexibleValue right)
    {
        var hasLeft = left.Type.HasValue || CheckHasValue(Settle(left));
        var hasRight = right.Type != TypeSymbol.Unit || CheckHasValue(Settle(right));
        if (!hasLeft || !hasRight)
            return false;

        // An expected type makes a conditional nullable, but not what its branches give.
        List<TypeSymbol> types = [.. ValueTypes(left).Where(static type => type.HasValue)];
        if (types.TrueForAll(static type => type == TypeSymbol.Null))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.NullWithoutType, left.Syntax.Span);
            return false;
        }

        if (!types.Exists(static type => type is NullableTypeSymbol))
            CheckNullOperator(left.Type.NonNullable, "??", syntax.Operator.Span);
        return true;
    }

    /// <summary>
    /// Builds the bound expression of <paramref name="coalesce"/> with the type <paramref name="type"/> (see <see cref="SettleOn"/>).
    /// </summary>
    private BoundExpression SettleCoalesce(FlexibleCoalesce coalesce, TypeSymbol type)
    {
        // The value of an operand that is no conditional is converted once it is known not to be null, unless that is known already.
        var operand = coalesce.Left.Nullable;
        var nullable = MadeNullable(type);
        var left = operand.Type is not NullableTypeSymbol ? SettleOn(operand, type)
            : operand is SettledValue { Expression: var settled } && CanConvert(settled, nullable) ? AsConvertible(settled, nullable)
            : SettleOn(operand, nullable);
        var right = SettleOn(coalesce.Right, type);
        if (type == TypeSymbol.Error || left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error)
            return new BoundErrorExpression(coalesce.Syntax);

        left = AsNullable(left);
        var present = PresentValueOf(left, coalesce.Syntax.Left);
        return new BoundNullCoalescingExpression(coalesce.Syntax, left, present.Variable, BindConversion(present, type), right);
    }
}
