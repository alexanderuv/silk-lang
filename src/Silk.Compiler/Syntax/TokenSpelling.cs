using System.Text.RegularExpressions;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>How a diagnostic spells a token: its text in quotes, or what it is, such as <c>end of file</c>.</summary>
internal static partial class TokenSpelling
{
    [GeneratedRegex(@"\w+")]
    private static partial Regex Word { get; }

    public static string Of(TokenKind kind) => kind switch
    {
        TokenKind.Invalid => "invalid token",
        TokenKind.EndOfFile => "end of file",

        TokenKind.Identifier => "identifier",
        TokenKind.IntegerLiteral => "integer literal",
        TokenKind.LongLiteral => "long literal",
        TokenKind.FloatLiteral => "float literal",
        TokenKind.DoubleLiteral => "double literal",
        TokenKind.CharacterLiteral => "character literal",
        TokenKind.StringLiteral => "string",
        TokenKind.RawStringLiteral => "raw string",

        TokenKind.StringStart => "string",
        TokenKind.StringContent => "string text",
        TokenKind.StringEnd => "end of string",
        TokenKind.InterpolatedIdentifier => "interpolated name",
        TokenKind.InterpolationStart => "'${'",
        TokenKind.InterpolationEnd => "'}'",

        TokenKind.Plus => "'+'",
        TokenKind.Minus => "'-'",
        TokenKind.Star => "'*'",
        TokenKind.Slash => "'/'",
        TokenKind.Percent => "'%'",
        TokenKind.Equals => "'='",
        TokenKind.LessThan => "'<'",
        TokenKind.GreaterThan => "'>'",
        TokenKind.Ampersand => "'&'",
        TokenKind.Pipe => "'|'",
        TokenKind.Bang => "'!'",
        TokenKind.Question => "'?'",
        TokenKind.QuestionDot => "'?.'",
        TokenKind.QuestionQuestion => "'??'",
        TokenKind.QuestionOpenBracket => "'?['",
        TokenKind.Dot => "'.'",
        TokenKind.Backslash => "'\\'",
        TokenKind.Tilde => "'~'",
        TokenKind.Caret => "'^'",

        TokenKind.OpenParen => "'('",
        TokenKind.CloseParen => "')'",
        TokenKind.OpenBrace => "'{'",
        TokenKind.CloseBrace => "'}'",
        TokenKind.OpenBracket => "'['",
        TokenKind.CloseBracket => "']'",
        TokenKind.Comma => "','",
        TokenKind.Colon => "':'",
        TokenKind.Semicolon => "';'",
        TokenKind.At => "'@'",

        _ => Keywords.TextOf(kind) is { } keyword
            ? $"'{keyword}'"
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, "The token kind has no spelling."),
    };

    /// <summary>
    /// Spells a token that was found in <paramref name="source"/>. One that has no text, or whose text would not read
    /// well in quotes, is spelled by its kind.
    /// </summary>
    public static string Of(Token token, SourceText source)
    {
        // The lexer ends an interpolation that was left open with an empty '}', where its string ends too.
        if (token.Span.Length == 0 && token.Kind == TokenKind.InterpolationEnd)
            return Of(TokenKind.StringEnd);

        return token.Span.Length == 0 || token.Kind is TokenKind.Invalid or TokenKind.CharacterLiteral
                or TokenKind.StringLiteral or TokenKind.RawStringLiteral or TokenKind.StringStart
                or TokenKind.StringContent or TokenKind.StringEnd
            ? Of(token.Kind)
            : $"'{source.GetText(token.Span)}'";
    }

    /// <summary>
    /// Spells a name for code that a message shows, with each hard keyword in backticks: <c>Outer.`class`</c>.
    /// </summary>
    public static string InCode(string name)
        => Word.Replace(name, static word => Keywords.IsHard(word.Value) ? $"`{word.Value}`" : word.Value);
}
