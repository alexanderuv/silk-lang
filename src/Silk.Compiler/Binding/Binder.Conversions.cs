using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Implicit conversions: where a value of one type is used as another (locals,
/// assignments, arguments, returns), and the operand conversions of operators.
/// </summary>
public sealed partial class Binder
{
    /// <summary>
    /// Converts <paramref name="expression"/> to <paramref name="targetType"/> if an
    /// implicit conversion exists, and otherwise reports why not and returns an
    /// error expression. Error-typed operands are passed through silently because
    /// their cause has already been reported.
    /// </summary>
    /// <param name="reportTypeMismatch">
    /// Reports a mismatch between unrelated types; defaults to <see cref="BindingDiagnostics.TypeMismatch"/>.
    /// </param>
    private BoundExpression BindConversion(BoundExpression expression, TypeSymbol targetType, Action? reportTypeMismatch = null)
    {
        var type = expression.Type;
        if (type == TypeSymbol.Error || targetType == TypeSymbol.Error || type == targetType)
            return expression;

        if (!CheckHasValue(expression))
            return new BoundErrorExpression(expression.Syntax);

        if (expression is BoundLiteralExpression { AdaptsToTargetType: true } literal && targetType.IsInteger)
        {
            var value = Convert.ToInt64(literal.Value);
            if (targetType.CanRepresent(value))
                return AdaptLiteral(literal, targetType);

            _diagnostics.Report(BindingDiagnostics.IntegerLiteralOutOfRange, literal.Syntax!.Span, value, targetType.Name);
            return new BoundErrorExpression(literal.Syntax);
        }

        if (Conversions.IsImplicit(type, targetType))
            return new BoundConversionExpression(expression, targetType);

        if (type.IsNumeric && targetType.IsNumeric)
        {
            _diagnostics.Report(BindingDiagnostics.ExplicitConversionRequired, expression.Syntax!.Span,
                type.Name, targetType.Name, Conversions.WhyNotImplicit(type, targetType));
        }
        else if (reportTypeMismatch != null)
        {
            reportTypeMismatch();
        }
        else
        {
            _diagnostics.Report(BindingDiagnostics.TypeMismatch, expression.Syntax!.Span, type.Name, targetType.Name);
        }

        return new BoundErrorExpression(expression.Syntax);
    }

    /// <summary>
    /// Binds an integer literal written without a suffix: <c>Int</c> if the value fits,
    /// otherwise <c>Long</c> (rule 5.1). Its type can still adapt to its context.
    /// </summary>
    private static BoundLiteralExpression UnsuffixedIntegerLiteral(SyntaxNode syntax, long value)
        => TypeSymbol.Int.CanRepresent(value)
            ? new BoundLiteralExpression(syntax, (int)value, TypeSymbol.Int, adaptsToTargetType: true)
            : new BoundLiteralExpression(syntax, value, TypeSymbol.Long, adaptsToTargetType: true);

    /// <summary>
    /// Retypes an adaptable integer literal as <paramref name="type"/>, whose range
    /// the caller has checked.
    /// </summary>
    private static BoundLiteralExpression AdaptLiteral(BoundLiteralExpression literal, TypeSymbol type)
    {
        var value = Convert.ChangeType(Convert.ToInt64(literal.Value), type.ClrType!, System.Globalization.CultureInfo.InvariantCulture);
        return new BoundLiteralExpression(literal.Syntax!, value, type);
    }

    /// <summary>
    /// Applies the operand conversions of a binary operator: an unsuffixed integer
    /// literal adopts the other operand's integer type when it fits, and 8- and
    /// 16-bit integers are promoted to <c>Int</c>.
    /// </summary>
    private static (BoundExpression Left, BoundExpression Right) ConvertOperands(BoundExpression left, BoundExpression right)
    {
        left = AdaptLiteralOperand(left, right.Type);
        right = AdaptLiteralOperand(right, left.Type);

        if (left.Type.IsInteger && right.Type.IsInteger)
        {
            var promotedLeft = PromoteNarrowOperand(left, right.Type);
            var promotedRight = PromoteNarrowOperand(right, left.Type);
            (left, right) = (promotedLeft, promotedRight);
        }

        return (left, right);
    }

    private static BoundExpression AdaptLiteralOperand(BoundExpression operand, TypeSymbol otherType)
    {
        if (operand is not BoundLiteralExpression { AdaptsToTargetType: true } literal || !otherType.IsInteger || literal.Type == otherType)
            return operand;

        return otherType.CanRepresent(Convert.ToInt64(literal.Value)) ? AdaptLiteral(literal, otherType) : operand;
    }

    /// <summary>
    /// Promotes an 8- or 16-bit integer operand to <c>Int</c>, as in Kotlin and C#,
    /// so narrow arithmetic yields <c>Int</c>. Next to a 32- or 64-bit unsigned
    /// operand it is left alone instead, since <c>Int</c> would not mix with it.
    /// </summary>
    private static BoundExpression PromoteNarrowOperand(BoundExpression operand, TypeSymbol otherType)
    {
        if (!operand.Type.IsNarrowInteger)
            return operand;

        if (otherType.NumericKind == NumericKind.UnsignedInteger && !otherType.IsNarrowInteger)
            return operand;

        return new BoundConversionExpression(operand, TypeSymbol.Int);
    }

    /// <summary>
    /// Promotes the operand of a unary arithmetic operator: 8- and 16-bit integers become <c>Int</c>.
    /// </summary>
    private static BoundExpression PromoteUnaryOperand(BoundExpression operand)
        => operand.Type.IsNarrowInteger ? new BoundConversionExpression(operand, TypeSymbol.Int) : operand;
}
