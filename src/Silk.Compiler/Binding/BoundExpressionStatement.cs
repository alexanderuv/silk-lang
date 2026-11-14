using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound expression statement.
/// </summary>
internal sealed class BoundExpressionStatement : BoundStatement
{
    public BoundExpressionStatement(SyntaxNode syntax, BoundExpression expression)
    {
        Syntax = syntax;
        Expression = expression;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitExpressionStatement(this);

    /// <summary>
    /// Gets the expression in this statement.
    /// </summary>
    public BoundExpression Expression { get; }
}
