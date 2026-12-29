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

    /// <summary>
    /// Gets the token with the name that it makes available.
    /// </summary>
    public Token DeclaredName => Alias ?? Name.Parts[^1];

    public override TextSpan Span
    {
        get
        {
            var end = Alias?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(ImportKeyword.Span.Start, end);
        }
    }

    public override string Description => "import directive";
}
