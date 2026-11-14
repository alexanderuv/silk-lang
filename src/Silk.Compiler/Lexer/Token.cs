using System.Collections.Immutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Represents a lexical token with its kind, span, value, and trivia.
/// </summary>
internal readonly struct Token
{
    public Token(
        TokenKind kind,
        TextSpan span,
        object? value,
        ImmutableArray<SyntaxTrivia> leadingTrivia,
        ImmutableArray<SyntaxTrivia> trailingTrivia)
    {
        Kind = kind;
        Span = span;
        Value = value;
        LeadingTrivia = leadingTrivia;
        TrailingTrivia = trailingTrivia;
    }

    /// <summary>
    /// Gets the kind of this token.
    /// </summary>
    public TokenKind Kind { get; }

    /// <summary>
    /// Gets the span of this token in the source.
    /// </summary>
    public TextSpan Span { get; }

    /// <summary>
    /// Gets the parsed value for literals (int, long, double, string, etc.), or null.
    /// </summary>
    public object? Value { get; }

    /// <summary>
    /// Gets the trivia before this token.
    /// </summary>
    public ImmutableArray<SyntaxTrivia> LeadingTrivia { get; }

    /// <summary>
    /// Gets the trivia after this token.
    /// </summary>
    public ImmutableArray<SyntaxTrivia> TrailingTrivia { get; }

    public override string ToString() => $"{Kind}@{Span}";
}
