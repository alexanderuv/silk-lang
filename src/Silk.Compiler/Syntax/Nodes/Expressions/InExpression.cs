using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a containment check expression (e.g., x in list, x !in range).
/// </summary>
internal sealed class InExpression(
    Expression element,
    Token? bangToken,
    Token inKeyword,
    Expression container) : Expression
{
    public Expression Element { get; } = element;
    public Token? BangToken { get; } = bangToken;
    public Token InKeyword { get; } = inKeyword;
    public Expression Container { get; } = container;
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Element.Span.Start, Container.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Element, Container];

    public override string Description => IsNegated ? "'!in' test" : "'in' test";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInExpression(this);
}
