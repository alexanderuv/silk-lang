using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents an import directive (e.g., import Foo.Bar).
/// </summary>
internal sealed class ImportDirective : SyntaxNode
{
    public ImportDirective(Token importKeyword, QualifiedName name, Token? asKeyword, Token? alias)
    {
        ImportKeyword = importKeyword;
        Name = name;
        AsKeyword = asKeyword;
        Alias = alias;
    }

    public Token ImportKeyword { get; }
    public QualifiedName Name { get; }
    public Token? AsKeyword { get; }
    public Token? Alias { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Alias?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(ImportKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Name };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitImportDirective(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitImportDirective(this);
}
