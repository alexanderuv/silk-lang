using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an identifier reference.
/// </summary>
internal sealed class IdentifierExpression : Expression
{
    public IdentifierExpression(Token identifier)
    {
        Identifier = identifier;
    }

    public Token Identifier { get; }
    public string Name => Identifier.Value as string ?? string.Empty;

    public override TextSpan Span => Identifier.Span;
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIdentifierExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitIdentifierExpression(this);
}
