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
    ImmutableArray<SyntaxTrivia> trailingTrivia,
    bool isMissing = false)
{
    /// <summary>
    /// Creates a zero-width token of <paramref name="kind"/> at <paramref name="position"/> that
    /// stands in for a token the source lacks.
    /// </summary>
    public static Token Missing(TokenKind kind, int position) =>
        new(kind, new TextSpan(position, 0), null, [], [], isMissing: true);

    /// <summary>
    /// Gets the kind of this token.
    /// </summary>
    public TokenKind Kind { get; } = kind;

    /// <summary>
    /// Gets the span of this token in the source.
    /// </summary>
    public TextSpan Span { get; } = span;

    /// <summary>
    /// Gets the parsed value for literals (int, long, double, string, etc.), or null.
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
    /// True if the parser synthesized this token for one the source lacks; it covers no text.
    /// </summary>
    public bool IsMissing { get; } = isMissing;

    /// <summary>
    /// True if <paramref name="next"/> is written against this token, with no trivia
    /// between them, so the two can spell one multi-token operator.
    /// </summary>
    public bool IsJoinedTo(Token next) =>
        TrailingTrivia.IsDefaultOrEmpty && next.LeadingTrivia.IsDefaultOrEmpty;

    public override string ToString() => $"{Kind}@{Span}";
}
