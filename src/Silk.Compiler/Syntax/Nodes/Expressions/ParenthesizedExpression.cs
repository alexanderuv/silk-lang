using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a parenthesized expression.
/// </summary>
internal sealed class ParenthesizedExpression(Token openParen, Expression expression, Token closeParen) : Expression
{
    public Token OpenParen { get; } = openParen;
    public Expression Expression { get; } = expression;
    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "parenthesized expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitParenthesizedExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitParenthesizedExpression(this);
}
