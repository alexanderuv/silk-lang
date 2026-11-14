using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Represents non-semantic syntax elements like whitespace and comments.
/// </summary>
internal readonly struct SyntaxTrivia
{
    public SyntaxTrivia(SyntaxTriviaKind kind, TextSpan span)
    {
        Kind = kind;
        Span = span;
    }

    /// <summary>
    /// Gets the kind of trivia.
    /// </summary>
    public SyntaxTriviaKind Kind { get; }

    /// <summary>
    /// Gets the span of this trivia in the source.
    /// </summary>
    public TextSpan Span { get; }

    public override string ToString() => $"{Kind}@{Span}";
}
