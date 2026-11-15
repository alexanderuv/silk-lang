using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents an expression used as a statement.
/// </summary>
internal sealed class ExpressionStatement(Expression expression) : Statement
{
    public Expression Expression { get; } = expression;

    public override TextSpan Span => Expression.Span;

    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "expression statement";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitExpressionStatement(this);
}
