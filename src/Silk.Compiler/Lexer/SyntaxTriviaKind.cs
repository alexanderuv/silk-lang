namespace Silk.Compiler.Lexer;

/// <summary>
/// Kinds of syntax trivia (non-semantic elements).
/// </summary>
public enum SyntaxTriviaKind
{
    Whitespace,
    EndOfLine,
    SingleLineComment,
    MultiLineComment
}
