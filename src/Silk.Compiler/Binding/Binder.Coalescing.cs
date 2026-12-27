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
    /// is when it is not null. An expected type applies to both (rule 7.6).
    /// </summary>
    private FlexibleValue BindCoalesce(BinaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        // 'Print' does not accept operands without a common type yet, as it does branches (rule 3.12.3). An argument of
        // a call that has been reported may be meant for a parameter that takes both operands.
        var isMisplaced = use is { AllowsMixedBranches: true, MemberType: ErrorTypeSymbol };
        use = use with { IsValueUsed = true, AllowsMixedBranches = isMisplaced, ExpectedType = isMisplaced ? TypeSymbol.Error : use.ExpectedType };

        // The operator sees the value on the left, also where nothing sees the result.
        var left = BindFlexible(syntax.Left, context, use with
        {
            ExpectedType = use.ExpectedType is { } expected ? MadeNullable(expected) : null,
            IsDiscardedInTheEnd = false,
        });
        if (left is SettledValue { Expression: var value })
            left = new SettledValue(ForNullOperator(value));
        var right = BindFlexible(syntax.Right, context, use);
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
    /// Checks that both operands of <paramref name="syntax"/> have a value and that the left one may be null, or reports why
    /// not. A jump on the right and a left operand that is never null are not yet supported.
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
        {
            ReportUnsupported(syntax.Operator.Span, "'??' on a value whose type is not nullable");
            return false;
        }

        if (right.Type != TypeSymbol.Nothing)
            return true;

        ReportUnsupported(right.Syntax.Span, "A jump on the right of '??'");
        return false;
    }

    /// <summary>
    /// Builds the bound expression of <paramref name="coalesce"/> with the type <paramref name="type"/> (see <see cref="SettleOn"/>).
    /// </summary>
    private BoundExpression SettleCoalesce(FlexibleCoalesce coalesce, TypeSymbol type)
    {
        // The value of an operand that is no conditional is converted once it is known not to be null.
        var nullable = MadeNullable(type);
        var operand = coalesce.Left.Nullable;
        var left = operand is SettledValue { Expression: var settled } && CanConvert(settled, nullable) ? settled : SettleOn(operand, nullable);
        var right = SettleOn(coalesce.Right, type);
        if (type == TypeSymbol.Error || left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error)
            return new BoundErrorExpression(coalesce.Syntax);

        var present = PresentValueOf(left, coalesce.Syntax.Left);
        return new BoundNullCoalescingExpression(coalesce.Syntax, left, present.Variable, BindConversion(present, type), right);
    }
}
