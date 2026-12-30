using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Statements in braces. A body whose braces are missing, which is an error, has neither of them but at least one
/// statement.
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
    /// Gets the <c>;</c> after statements, of which there may be fewer than statements, because a newline also ends
    /// one.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token? CloseBrace { get; } = closeBrace;

    // Kept, because without braces it depends on two statements: finding it each time would take twice as long for each
    // such block in another.
    public override TextSpan Span => _span ??= TextSpan.FromBounds(
        OpenBrace?.Span.Start ?? Statements[0].Span.Start,
        CloseBrace?.Span.End ?? Math.Max(Statements[^1].Span.End, Semicolons.IsEmpty ? 0 : Semicolons[^1].Span.End));

    public override string Description => "block";
}
