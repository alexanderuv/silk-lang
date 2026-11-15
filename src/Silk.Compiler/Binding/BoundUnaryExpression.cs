using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a prefix unary operator applied to an operand.
/// </summary>
internal sealed class BoundUnaryExpression(
    SyntaxNode syntax,
    BoundUnaryOperator op,
    BoundExpression operand) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitUnaryExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitUnaryExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitUnaryExpression(this);

    /// <summary>
    /// Gets the resolved operator.
    /// </summary>
    public BoundUnaryOperator Operator { get; } = op;

    /// <summary>
    /// Gets the operand, already of the operator's operand type.
    /// </summary>
    public BoundExpression Operand { get; } = operand;

    /// <inheritdoc/>
    public override TypeSymbol Type => Operator.ResultType;
}
