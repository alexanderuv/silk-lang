using System.Collections.Immutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Represents a lexical token with its kind, span, value, and trivia.
/// </summary>
internal readonly struct Token(
    TokenKind kind,
    TextSpan span,
    object? value,
    ImmutableArray<SyntaxTrivia> leadingTrivia,
    ImmutableArray<SyntaxTrivia> trailingTrivia)
{
    /// <summary>
    /// Gets the kind of this token.
    /// </summary>
    public TokenKind Kind { get; } = kind;

    /// <summary>
    /// Gets the span of this token in the source.
    /// </summary>
    public TextSpan Span { get; } = span;

    /// <summary>
    /// Gets the parsed value of a literal (int, long, double, string, etc.), the text of an
    /// identifier or keyword, or null.
    /// </summary>
    public object? Value { get; } = value;

    /// <summary>
    /// Gets the trivia before this token.
    /// </summary>
    public ImmutableArray<SyntaxTrivia> LeadingTrivia { get; } = leadingTrivia;

    /// <summary>
    /// Gets the trivia after this token.
    /// </summary>
    public ImmutableArray<SyntaxTrivia> TrailingTrivia { get; } = trailingTrivia;

    /// <summary>
    /// True if <paramref name="next"/> is written against this token, with no trivia
    /// between them, so the two can spell one multi-token operator.
    /// </summary>
    public bool IsJoinedTo(Token next) =>
        TrailingTrivia.IsDefaultOrEmpty && next.LeadingTrivia.IsDefaultOrEmpty;

    public override string ToString() => $"{Kind}@{Span}";
}
