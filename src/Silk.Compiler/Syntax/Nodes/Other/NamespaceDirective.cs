using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a namespace directive (e.g., namespace Foo.Bar).
/// </summary>
internal sealed class NamespaceDirective(Token namespaceKeyword, QualifiedName name) : SyntaxNode
{
    public Token NamespaceKeyword { get; } = namespaceKeyword;
    public QualifiedName Name { get; } = name;

    public override TextSpan Span => TextSpan.FromBounds(NamespaceKeyword.Span.Start, Name.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Name];

    public override string Description => "namespace directive";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitNamespaceDirective(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitNamespaceDirective(this);
}
