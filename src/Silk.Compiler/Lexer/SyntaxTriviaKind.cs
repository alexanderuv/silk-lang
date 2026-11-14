namespace Silk.Compiler.Lexer;

/// <summary>
/// Kinds of syntax trivia (non-semantic elements).
/// </summary>
internal enum SyntaxTriviaKind
{
    Whitespace,
    EndOfLine,
    SingleLineComment,
    MultiLineComment
}
