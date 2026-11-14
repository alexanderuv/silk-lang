using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a binary operator applied to two operands.
/// </summary>
internal sealed class BoundBinaryExpression : BoundExpression
{
    public BoundBinaryExpression(SyntaxNode syntax, BoundExpression left, BoundBinaryOperator op, BoundExpression right)
    {
        Syntax = syntax;
        Left = left;
        Operator = op;
        Right = right;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBinaryExpression(this);

    /// <summary>
    /// Gets the left operand, already of the operator's left type.
    /// </summary>
    public BoundExpression Left { get; }

    /// <summary>
    /// Gets the resolved operator.
    /// </summary>
    public BoundBinaryOperator Operator { get; }

    /// <summary>
    /// Gets the right operand, already of the operator's right type.
    /// </summary>
    public BoundExpression Right { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => Operator.ResultType;
}
