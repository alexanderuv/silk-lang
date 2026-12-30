using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>Whitespace or a comment. Tokens keep them for tools such as formatters and editors.</summary>
internal readonly record struct SyntaxTrivia(SyntaxTriviaKind Kind, TextSpan Span)
{
    public override string ToString() => $"{Kind}@{Span}";
}
