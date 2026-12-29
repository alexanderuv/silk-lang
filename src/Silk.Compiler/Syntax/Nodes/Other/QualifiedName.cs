using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a qualified name (e.g., Foo.Bar.Baz).
/// </summary>
internal sealed class QualifiedName(ImmutableArray<Token> parts, ImmutableArray<Token> separators) : SyntaxNode
{
    public ImmutableArray<Token> Parts { get; } = parts;
    public ImmutableArray<Token> Separators { get; } = separators;

    /// <summary>
    /// Gets the names in it, outermost first.
    /// </summary>
    public IEnumerable<string> Names => Parts.Select(static part => part.Value as string ?? "");

    public string FullName => string.Join('.', Names);

    public override TextSpan Span
    {
        get
        {
            if (Parts.Length == 0)
                return new TextSpan(0, 0);
            return TextSpan.FromBounds(Parts[0].Span.Start, Parts[^1].Span.End);
        }
    }

    public override string Description => "qualified name";
}
