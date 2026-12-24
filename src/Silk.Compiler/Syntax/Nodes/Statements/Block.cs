using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a block of statements. The body of a control flow statement without its braces, which is an error,
/// has neither of them, but at least one statement.
/// </summary>
internal sealed class Block(
    Token? openBrace,
    ImmutableArray<Statement> statements,
    ImmutableArray<Token> semicolons,
    Token? closeBrace) : SyntaxNode
{
    private TextSpan? _span;

    public Token? OpenBrace { get; } = openBrace;
    public ImmutableArray<Statement> Statements { get; } = statements;

    /// <summary>
    /// Gets the <c>;</c> written after statements. A statement may also end at a newline
    /// or at the <c>}</c>, so there may be fewer than there are statements.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token? CloseBrace { get; } = closeBrace;

    // It is found only once: without braces it depends on two statements, so finding it each time would take twice as long
    // for each such block in another.
    public override TextSpan Span => _span ??= TextSpan.FromBounds(
        OpenBrace?.Span.Start ?? Statements[0].Span.Start,
        CloseBrace?.Span.End ?? Math.Max(Statements[^1].Span.End, Semicolons.IsEmpty ? 0 : Semicolons[^1].Span.End));

    public override string Description => "block";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBlock(this);
}
