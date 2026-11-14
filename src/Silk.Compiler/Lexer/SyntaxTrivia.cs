using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Represents non-semantic syntax elements like whitespace and comments.
/// </summary>
internal readonly struct SyntaxTrivia(SyntaxTriviaKind kind, TextSpan span)
{
    /// <summary>
    /// Gets the kind of trivia.
    /// </summary>
    public SyntaxTriviaKind Kind { get; } = kind;

    /// <summary>
    /// Gets the span of this trivia in the source.
    /// </summary>
    public TextSpan Span { get; } = span;

    public override string ToString() => $"{Kind}@{Span}";
}
