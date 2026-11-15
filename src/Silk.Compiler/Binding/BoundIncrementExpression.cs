using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>++x</c>, <c>x++</c>, <c>--x</c> or <c>x--</c> on a <c>var</c> local. The
/// variable keeps its type, wrapping around on overflow. As an expression, the
/// prefix forms yield the new value and the postfix forms the old one.
/// </summary>
internal sealed class BoundIncrementExpression(
    SyntaxNode syntax,
    VariableSymbol variable,
    BoundUnaryOperator op) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitIncrementExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitIncrementExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitIncrementExpression(this);

    /// <summary>
    /// Gets the variable being incremented or decremented.
    /// </summary>
    public VariableSymbol Variable { get; } = variable;

    /// <summary>
    /// Gets the resolved increment or decrement operator.
    /// </summary>
    public BoundUnaryOperator Operator { get; } = op;

    /// <summary>
    /// Gets whether the expression yields the new value (prefix) rather than the old one.
    /// </summary>
    public bool IsPrefix => Operator.SyntaxKind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PrefixDecrement;

    /// <inheritdoc/>
    public override TypeSymbol Type => Variable.Type;
}
