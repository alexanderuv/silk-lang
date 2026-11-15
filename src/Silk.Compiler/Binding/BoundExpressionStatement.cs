using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound expression statement.
/// </summary>
internal sealed class BoundExpressionStatement(SyntaxNode syntax, BoundExpression expression) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitExpressionStatement(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitExpressionStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitExpressionStatement(this);

    /// <summary>
    /// Gets the expression in this statement.
    /// </summary>
    public BoundExpression Expression { get; } = expression;
}
