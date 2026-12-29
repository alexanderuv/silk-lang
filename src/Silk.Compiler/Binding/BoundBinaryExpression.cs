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

    /// <summary>
    /// Gets the operands of a chain of <c>String + value</c> that this is the last <c>+</c> of, in source order: of
    /// <c>a + b + c</c>, which is <c>(a + b) + c</c>, all three. Each is converted to text. The chain can be too long to recurse into.
    /// </summary>
    public IReadOnlyList<BoundExpression> GetConcatenated()
    {
        List<BoundExpression> operands = [];
        BoundExpression first = this;
        while (first is BoundBinaryExpression { Operator.Kind: BoundBinaryOperatorKind.StringConcatenation } binary)
        {
            operands.Add(binary.Right);
            first = binary.Left;
        }

        operands.Add(first);
        operands.Reverse();
        return operands;
    }
}
