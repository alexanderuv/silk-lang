using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a containment check expression (e.g., x in list, x !in range).
/// </summary>
internal sealed class InExpression : Expression
{
    public InExpression(Expression element, Token? bangToken, Token inKeyword, Expression container)
    {
        Element = element;
        BangToken = bangToken;
        InKeyword = inKeyword;
        Container = container;
    }

    public Expression Element { get; }
    public Token? BangToken { get; }
    public Token InKeyword { get; }
    public Expression Container { get; }
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Element.Span.Start, Container.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Element, Container };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInExpression(this);
}
