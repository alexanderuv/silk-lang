using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a namespace directive (e.g., namespace Foo.Bar).
/// </summary>
internal sealed class NamespaceDirective : SyntaxNode
{
    public NamespaceDirective(Token namespaceKeyword, QualifiedName name)
    {
        NamespaceKeyword = namespaceKeyword;
        Name = name;
    }

    public Token NamespaceKeyword { get; }
    public QualifiedName Name { get; }

    public override TextSpan Span => TextSpan.FromBounds(NamespaceKeyword.Span.Start, Name.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Name };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitNamespaceDirective(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitNamespaceDirective(this);
}
