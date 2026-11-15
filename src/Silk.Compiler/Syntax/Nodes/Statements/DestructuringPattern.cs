using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// A parenthesized list of names that a value is destructured into, as in
/// <c>for (key, value) in pairs</c>.
/// </summary>
internal sealed class DestructuringPattern(Token openParen, ImmutableArray<Token> names, Token closeParen) : SyntaxNode
{
    public Token OpenParen { get; } = openParen;

    /// <summary>
    /// Gets the names, without the commas between them.
    /// </summary>
    public ImmutableArray<Token> Names { get; } = names;

    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);
    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "destructuring pattern";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDestructuringPattern(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitDestructuringPattern(this);
}
