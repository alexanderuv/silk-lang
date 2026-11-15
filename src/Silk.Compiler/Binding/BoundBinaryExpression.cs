using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a binary operator applied to two operands.
/// </summary>
internal sealed class BoundBinaryExpression(
    SyntaxNode syntax,
    BoundExpression left,
    BoundBinaryOperator op,
    BoundExpression right) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBinaryExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitBinaryExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitBinaryExpression(this);

    /// <summary>
    /// Gets the left operand, already of the operator's left type.
    /// </summary>
    public BoundExpression Left { get; } = left;

    /// <summary>
    /// Gets the resolved operator.
    /// </summary>
    public BoundBinaryOperator Operator { get; } = op;

    /// <summary>
    /// Gets the right operand, already of the operator's right type.
    /// </summary>
    public BoundExpression Right { get; } = right;

    /// <inheritdoc/>
    public override TypeSymbol Type => Operator.ResultType;
}
