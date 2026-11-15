using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents the 'self' keyword expression.
/// </summary>
internal sealed class SelfExpression(Token selfKeyword) : Expression
{
    public Token SelfKeyword { get; } = selfKeyword;

    public override TextSpan Span => SelfKeyword.Span;
    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "'self' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSelfExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSelfExpression(this);
}
