using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a qualified name (e.g., Foo.Bar.Baz).
/// </summary>
internal sealed class QualifiedName : SyntaxNode
{
    public QualifiedName(ImmutableArray<Token> parts, ImmutableArray<Token> separators)
    {
        Parts = parts;
        Separators = separators;
    }

    public ImmutableArray<Token> Parts { get; }
    public ImmutableArray<Token> Separators { get; }

    public string FullName => string.Join(".", Parts.Select(p => p.Value as string ?? string.Empty));

    public override TextSpan Span
    {
        get
        {
            if (Parts.Length == 0)
                return new TextSpan(0, 0);
            return TextSpan.FromBounds(Parts[0].Span.Start, Parts[^1].Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitQualifiedName(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitQualifiedName(this);
}
