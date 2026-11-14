using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a prefix unary operator applied to an operand.
/// </summary>
internal sealed class BoundUnaryExpression : BoundExpression
{
    public BoundUnaryExpression(SyntaxNode syntax, BoundUnaryOperator op, BoundExpression operand)
    {
        Syntax = syntax;
        Operator = op;
        Operand = operand;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitUnaryExpression(this);

    /// <summary>
    /// Gets the resolved operator.
    /// </summary>
    public BoundUnaryOperator Operator { get; }

    /// <summary>
    /// Gets the operand, already of the operator's operand type.
    /// </summary>
    public BoundExpression Operand { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => Operator.ResultType;
}
