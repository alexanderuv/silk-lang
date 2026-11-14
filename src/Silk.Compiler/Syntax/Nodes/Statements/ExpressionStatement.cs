using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents an expression used as a statement.
/// </summary>
internal sealed class ExpressionStatement : Statement
{
    public ExpressionStatement(Expression expression, Token? semicolon)
    {
        Expression = expression;
        Semicolon = semicolon;
    }

    public Expression Expression { get; }
    public Token? Semicolon { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Semicolon?.Span.End ?? Expression.Span.End;
            return TextSpan.FromBounds(Expression.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionStatement(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitExpressionStatement(this);
}
