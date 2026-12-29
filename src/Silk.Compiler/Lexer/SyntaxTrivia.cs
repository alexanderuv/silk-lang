using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Represents non-semantic syntax elements like whitespace and comments. The tokens keep them for
/// tools such as formatters and editors.
/// </summary>
/// <param name="Kind">The kind of trivia.</param>
/// <param name="Span">The span of this trivia in the source.</param>
internal readonly record struct SyntaxTrivia(SyntaxTriviaKind Kind, TextSpan Span)
{
    public override string ToString() => $"{Kind}@{Span}";
}
