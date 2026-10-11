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
    /// <param name="expression">The bound value being used.</param>
    /// <param name="targetType">The type the context expects.</param>
    /// <param name="reportTypeMismatch">
    /// Reports a mismatch between unrelated types; defaults to <see cref="BindingDiagnostics.TypeMismatch"/>.
    /// </param>
    private BoundExpression BindConversion(BoundExpression expression, TypeSymbol targetType, Action? reportTypeMismatch = null)
    {
        var type = expression.Type;
        if (type == TypeSymbol.Error || targetType == TypeSymbol.Error || type == targetType)
            return expression;

        // An expression that never completes stands in for a value of any type.
        if (type == TypeSymbol.Nothing)
            return expression;

        if (!CheckHasValue(expression))
            return new BoundErrorExpression(expression.Syntax);

        if (expression is BoundLiteralExpression { AdaptsToTargetType: true } literal)
        {
            var value = Convert.ToInt64(literal.Value);
            if (targetType.IsInteger)
            {
                if (targetType.CanRepresent(value))
                    return AdaptLiteral(literal, targetType);

                _diagnostics.Report(BindingDiagnostics.IntegerLiteralOutOfRange, literal.Syntax!.Span, value, targetType.Name);
                return new BoundErrorExpression(literal.Syntax);
            }

            if (targetType.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, targetType))
                return AdaptLiteral(literal, targetType);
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
    /// Applies the operand conversions of a binary operator, in order:
    /// <list type="number">
    /// <item>an unsuffixed integer literal adopts the other operand's numeric type when it fits exactly;</item>
    /// <item>signed and unsigned integer operands are left as they are: they never mix;</item>
    /// <item>two 8- or 16-bit integer operands (or one and an <c>Int</c> literal) are both promoted to <c>Int</c>, as in Kotlin and C#;</item>
    /// <item>otherwise, if one operand's type converts implicitly to the other's, it is widened to it.</item>
    /// </list>
    /// When no step makes the types equal, the operator lookup fails and the caller reports it.
    /// </summary>
    private static (BoundExpression Left, BoundExpression Right) ConvertOperands(BoundExpression left, BoundExpression right)
    {
        left = AdaptLiteralOperand(left, right.Type);
        right = AdaptLiteralOperand(right, left.Type);

        // A literal that does not fit a narrow operand's type still takes part in
        // narrow arithmetic: `b * 1000` is an Int whatever b's signedness.
        var leftIsNarrow = left.Type.IsNarrowInteger || IsIntLiteralNextToNarrow(left, right);
        var rightIsNarrow = right.Type.IsNarrowInteger || IsIntLiteralNextToNarrow(right, left);
        var literalJoinsNarrow = leftIsNarrow != left.Type.IsNarrowInteger || rightIsNarrow != right.Type.IsNarrowInteger;

        if (Conversions.IsSignedUnsignedMix(left.Type, right.Type) && !literalJoinsNarrow)
            return (left, right);

        if (leftIsNarrow && rightIsNarrow)
            return (PromoteToInt(left), PromoteToInt(right));

        if (left.Type.IsNumeric && right.Type.IsNumeric && left.Type != right.Type)
        {
            if (Conversions.IsImplicit(left.Type, right.Type))
                left = new BoundConversionExpression(left, right.Type);
            else if (Conversions.IsImplicit(right.Type, left.Type))
                right = new BoundConversionExpression(right, left.Type);
        }

        return (left, right);
    }

    /// <summary>
    /// Whether <paramref name="operand"/> is an unsuffixed <c>Int</c> literal next to an
    /// 8- or 16-bit integer, which it did not fit. It is a constant rather than a signed
    /// value, so it joins the narrow arithmetic instead of counting as a signed operand.
    /// </summary>
    private static bool IsIntLiteralNextToNarrow(BoundExpression operand, BoundExpression other)
        => operand is BoundLiteralExpression { AdaptsToTargetType: true } && operand.Type == TypeSymbol.Int && other.Type.IsNarrowInteger;

    private static BoundExpression PromoteToInt(BoundExpression operand)
        => operand.Type == TypeSymbol.Int ? operand : new BoundConversionExpression(operand, TypeSymbol.Int);

    private static BoundExpression AdaptLiteralOperand(BoundExpression operand, TypeSymbol otherType)
    {
        if (operand is not BoundLiteralExpression { AdaptsToTargetType: true } literal || literal.Type == otherType)
            return operand;

        var value = Convert.ToInt64(literal.Value);
        var fits = otherType.IsInteger
            ? otherType.CanRepresent(value)
            : otherType.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, otherType);

        return fits ? AdaptLiteral(literal, otherType) : operand;
    }

    /// <summary>
    /// Promotes the operand of a unary arithmetic operator: 8- and 16-bit integers become <c>Int</c>.
    /// </summary>
    private static BoundExpression PromoteUnaryOperand(BoundExpression operand)
        => operand.Type.IsNarrowInteger ? PromoteToInt(operand) : operand;
}
