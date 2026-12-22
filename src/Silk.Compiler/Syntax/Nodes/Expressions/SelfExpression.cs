using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents <c>self</c>, or <c>self@T</c>, the <c>self</c> of the type <c>T</c> around it.
/// </summary>
internal sealed class SelfExpression(Token selfKeyword, Token? atToken, Token? label) : Expression
{
    public Token SelfKeyword { get; } = selfKeyword;
    public Token? AtToken { get; } = atToken;
    public Token? Label { get; } = label;

    public override TextSpan Span => TextSpan.FromBounds(SelfKeyword.Span.Start, (Label ?? SelfKeyword).Span.End);

    public override string Description => "'self' expression";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSelfExpression(this);
}
