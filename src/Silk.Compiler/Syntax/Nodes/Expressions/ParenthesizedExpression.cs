using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a parenthesized expression.
/// </summary>
internal sealed class ParenthesizedExpression : Expression
{
    public ParenthesizedExpression(Token openParen, Expression expression, Token closeParen)
    {
        OpenParen = openParen;
        Expression = expression;
        CloseParen = closeParen;
    }

    public Token OpenParen { get; }
    public Expression Expression { get; }
    public Token CloseParen { get; }

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitParenthesizedExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitParenthesizedExpression(this);
}
