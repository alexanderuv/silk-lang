using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a block of statements.
/// </summary>
internal sealed class Block(
    Token openBrace,
    ImmutableArray<Statement> statements,
    ImmutableArray<Token> semicolons,
    Token closeBrace) : SyntaxNode
{
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<Statement> Statements { get; } = statements;

    /// <summary>
    /// Gets the <c>;</c> written after statements. A statement may also end at a newline
    /// or at the <c>}</c>, so there may be fewer than there are statements.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);

    public override string Description => "block";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBlock(this);
}
