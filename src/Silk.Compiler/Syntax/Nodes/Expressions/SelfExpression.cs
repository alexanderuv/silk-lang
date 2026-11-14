using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents the 'self' keyword expression.
/// </summary>
internal sealed class SelfExpression : Expression
{
    public SelfExpression(Token selfKeyword)
    {
        SelfKeyword = selfKeyword;
    }

    public Token SelfKeyword { get; }

    public override TextSpan Span => SelfKeyword.Span;
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSelfExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitSelfExpression(this);
}
