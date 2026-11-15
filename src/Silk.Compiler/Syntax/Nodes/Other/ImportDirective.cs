using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents an import directive (e.g., import Foo.Bar).
/// </summary>
internal sealed class ImportDirective(
    Token importKeyword,
    QualifiedName name,
    Token? asKeyword,
    Token? alias) : SyntaxNode
{
    public Token ImportKeyword { get; } = importKeyword;
    public QualifiedName Name { get; } = name;
    public Token? AsKeyword { get; } = asKeyword;
    public Token? Alias { get; } = alias;

    public override TextSpan Span
    {
        get
        {
            var end = Alias?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(ImportKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [Name];

    public override string Description => "import directive";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitImportDirective(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitImportDirective(this);
}
