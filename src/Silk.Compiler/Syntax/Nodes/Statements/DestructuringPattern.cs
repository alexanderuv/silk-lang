using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// A parenthesized list of names that a value is destructured into, as in
/// <c>for (key, value) in pairs</c>.
/// </summary>
internal sealed class DestructuringPattern(
    Token openParen,
    ImmutableArray<Token> names,
    ImmutableArray<Token> commas,
    ErrorNode? skipped,
    Token closeParen) : SyntaxNode
{
    public Token OpenParen { get; } = openParen;

    /// <summary>
    /// Gets the names, without the commas between them.
    /// </summary>
    public ImmutableArray<Token> Names { get; } = names;

    /// <summary>Gets the <c>,</c> tokens between the names.</summary>
    public ImmutableArray<Token> Commas { get; } = commas;

    /// <summary>
    /// Gets the tokens recovery skipped before the closer, as one error node, or
    /// <see langword="null"/> when none were skipped.
    /// </summary>
    public ErrorNode? Skipped { get; } = skipped;

    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);
    public override IEnumerable<SyntaxNode> Children => Skipped is null ? [] : [Skipped];

    public override string Description => "destructuring pattern";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDestructuringPattern(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitDestructuringPattern(this);
}
