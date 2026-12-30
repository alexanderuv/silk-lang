using System.Collections.Immutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

internal readonly struct Token(
    TokenKind kind,
    TextSpan span,
    object? value,
    ImmutableArray<SyntaxTrivia> leadingTrivia,
    ImmutableArray<SyntaxTrivia> trailingTrivia)
{
    public TokenKind Kind { get; } = kind;

    public TextSpan Span { get; } = span;

    /// <summary>Gets the parsed value of a literal, the text of a name or keyword, or <see langword="null"/>.</summary>
    public object? Value { get; } = value;

    public ImmutableArray<SyntaxTrivia> LeadingTrivia { get; } = leadingTrivia;

    public ImmutableArray<SyntaxTrivia> TrailingTrivia { get; } = trailingTrivia;

    /// <summary>Whether nothing is between the two tokens, so that they can be one operator.</summary>
    public bool IsJoinedTo(Token next) =>
        TrailingTrivia.IsDefaultOrEmpty && next.LeadingTrivia.IsDefaultOrEmpty;

    /// <summary>
    /// Whether a newline is between this token and the next one. The first newline belongs to this token and any others
    /// to the next, so both are checked.
    /// </summary>
    public bool IsLastOnLineBefore(Token next) => HasEndOfLine(TrailingTrivia) || HasEndOfLine(next.LeadingTrivia);

    private static bool HasEndOfLine(ImmutableArray<SyntaxTrivia> trivia)
    {
        foreach (var item in trivia)
        {
            if (item.Kind == SyntaxTriviaKind.EndOfLine)
                return true;
        }

        return false;
    }

    public override string ToString() => $"{Kind}@{Span}";
}
