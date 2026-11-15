using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Implicit conversions: where a value of one type is used as another (locals,
/// assignments, arguments, returns). The operand conversions of operators belong
/// to the <see cref="OperatorTable"/>.
/// </summary>
internal sealed partial class Binder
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
    /// Reports a mismatch between unrelated types; defaults to <see cref="DiagnosticDescriptors.Binder.TypeMismatch"/>.
    /// </param>
    private BoundExpression BindConversion(BoundExpression expression, TypeSymbol targetType, Action? reportTypeMismatch = null)
    {
        var type = expression.Type;
        if (type == TypeSymbol.Error || targetType == TypeSymbol.Error || type == targetType)
            return expression;

        // An expression that never completes stands in for a value of any type.
        if (type == TypeSymbol.Nothing)
            return expression;

        // A conditional converts branch by branch, so a literal branch can adapt to
        // the target type: `let b: UInt8 = if c { 1 } else { 2 }`.
        if (expression is BoundIfExpression or BoundBlockExpression && CanConvert(expression, targetType))
            return ConvertBranches(expression, targetType);

        if (!CheckHasValue(expression))
            return new BoundErrorExpression(expression.Syntax);

        if (expression is BoundLiteralExpression { AdaptsToTargetType: true } literal)
        {
            var value = Convert.ToInt64(literal.Value);
            if (targetType.IsInteger)
            {
                if (targetType.CanRepresent(value))
                    return literal.AdaptTo(targetType);

                _diagnostics.Report(DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, literal.Syntax.Span, value, targetType.Name);
                return new BoundErrorExpression(literal.Syntax);
            }

            if (targetType.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, targetType))
                return literal.AdaptTo(targetType);
        }

        if (Conversions.IsImplicit(type, targetType))
            return new BoundConversionExpression(expression, targetType);

        if (type.IsNumeric && targetType.IsNumeric)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitConversionRequired, expression.Syntax!.Span,
                type.Name, targetType.Name, Conversions.WhyNotImplicit(type, targetType));
        }
        else if (reportTypeMismatch is not null)
        {
            reportTypeMismatch();
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeMismatch, expression.Syntax!.Span, type.Name, targetType.Name);
        }

        return new BoundErrorExpression(expression.Syntax);
    }

    /// <summary>
    /// Gets whether <paramref name="expression"/> converts implicitly to
    /// <paramref name="targetType"/>, by the rules of <see cref="BindConversion"/>,
    /// without reporting anything.
    /// </summary>
    private static bool CanConvert(BoundExpression expression, TypeSymbol targetType)
    {
        var type = expression.Type;
        if (type == targetType || type == TypeSymbol.Nothing || type == TypeSymbol.Error || targetType == TypeSymbol.Error)
            return true;

        switch (expression)
        {
            case BoundLiteralExpression { AdaptsToTargetType: true } literal:
                var value = Convert.ToInt64(literal.Value);
                if (targetType.IsInteger)
                    return targetType.CanRepresent(value);
                if (targetType.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, targetType))
                    return true;
                break;
            case BoundIfExpression { Else: not null } ifExpression:
                return CanConvert(ifExpression.Then, targetType) && CanConvert(ifExpression.Else, targetType);
            case BoundBlockExpression { Value: not null } block:
                return CanConvert(block.Value, targetType);
        }

        return type.HasValue && Conversions.IsImplicit(type, targetType);
    }

    /// <summary>
    /// Converts each branch of a conditional (or the value of a block) that
    /// <see cref="CanConvert"/> accepts.
    /// </summary>
    private BoundExpression ConvertBranches(BoundExpression expression, TypeSymbol targetType) => expression switch
    {
        BoundIfExpression { Else: { } @else } e => new BoundIfExpression(e.Syntax, e.Condition,
            BindConversion(e.Then, targetType), BindConversion(@else, targetType), targetType),
        BoundBlockExpression { Value: { } value } e => new BoundBlockExpression(e.Syntax, e.Statements, BindConversion(value, targetType)),
        _ => throw new UnreachableException($"Unexpected conditional '{expression.GetType().Name}'."),
    };

    /// <summary>
    /// Binds an integer literal written without a suffix: <c>Int</c> if the value fits,
    /// otherwise <c>Long</c> (rule 5.1). Its type can still adapt to its context.
    /// </summary>
    private static BoundLiteralExpression UnsuffixedIntegerLiteral(SyntaxNode syntax, long value)
        => TypeSymbol.Int.CanRepresent(value)
            ? new BoundLiteralExpression(syntax, (int)value, TypeSymbol.Int, adaptsToTargetType: true)
            : new BoundLiteralExpression(syntax, value, TypeSymbol.Long, adaptsToTargetType: true);
}
