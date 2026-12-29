using System.Globalization;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

/// <summary>
/// <c>\uXXXX</c> escapes, and floating-point literals that do not depend on the
/// machine's culture.
/// </summary>
public sealed class LexerUnicodeAndFloatTests
{
    private static (List<Token> Tokens, Silk.Compiler.Lexer.Lexer Lexer) Tokenize(string text)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(text));
        return (lexer.Tokenize().ToList(), lexer);
    }

    [Theory]
    [InlineData(@"'\u0041'", 'A')]
    [InlineData(@"'\u00e9'", '\u00e9')]
    [InlineData(@"'\uFFFF'", '\uFFFF')]
    public void UnicodeEscapeInCharacterLiteral_ProducesThatCharacter(string text, char expected)
    {
        var (tokens, lexer) = Tokenize(text);

        Assert.Empty(lexer.Diagnostics);
        Assert.Equal(TokenKind.CharacterLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Fact]
    public void UnicodeEscapeInString_ProducesThatCharacter()
    {
        var (tokens, lexer) = Tokenize("\"\\u0048i\\u0021\"");

        Assert.Empty(lexer.Diagnostics);
        Assert.Equal("Hi!", tokens[1].Value);
    }

    [Theory]
    [InlineData(@"'\u12'", @"\u12", 1, 4)]
    [InlineData(@"'\u12G4'", @"\u12", 1, 4)]
    [InlineData(@"'\u'", @"\u", 1, 2)]
    [InlineData("\"a\\uXYZW\"", @"\u", 2, 2)]
    public void MalformedUnicodeEscape_ReportsDiagnostic(string text, string escape, int start, int length)
    {
        var (_, lexer) = Tokenize(text);

        var diagnostic = lexer.Diagnostics.First();
        Assert.Equal($"Invalid Unicode escape sequence '{escape}'; expected exactly four hexadecimal digits", diagnostic.Message);
        Assert.Equal(new TextSpan(start, length), diagnostic.Span);
    }

    [Theory]
    [InlineData("3.14", 3.14)]
    [InlineData("1.5e3", 1500.0)]
    [InlineData("2.5E-1", 0.25)]
    [InlineData("1_000.5", 1000.5)]
    public void DoubleLiteral_ParsesTheSameUnderEveryCulture(string text, double expected)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // German uses ',' as its decimal separator and '.' to group thousands.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var (tokens, lexer) = Tokenize(text);

            Assert.Empty(lexer.Diagnostics);
            Assert.Equal(TokenKind.DoubleLiteral, tokens[0].Kind);
            Assert.Equal(expected, tokens[0].Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("1e400", "Double")]
    [InlineData("1e40f", "Float")]
    public void FloatingPointLiteralTooLarge_ReportsOutOfRange(string text, string type)
    {
        var (_, lexer) = Tokenize(text);

        Assert.Equal($"Numeric literal '{text}' is out of range for type '{type}'", Assert.Single(lexer.Diagnostics).Message);
    }

    [Theory]
    [InlineData("1.5L")]
    [InlineData("1e3L")]
    public void LongSuffixOnFloatingPointLiteral_IsInvalid(string text)
    {
        var (_, lexer) = Tokenize(text);

        Assert.Equal($"Invalid numeric literal '{text}'", Assert.Single(lexer.Diagnostics).Message);
    }

    [Fact]
    public void FloatLiteral_IsRoundedOnceToFloat()
    {
        // Rounding to double first and then to float would give 1.0 instead.
        var (tokens, _) = Tokenize("1.00000005960464477539062500001f");

        Assert.Equal(1.00000005960464477539062500001f, tokens[0].Value);
    }

    [Theory]
    [InlineData(@"'\uZZ12'", @"Invalid Unicode escape sequence '\u'; expected exactly four hexadecimal digits")]
    [InlineData("'ab'", "Invalid character literal")]
    [InlineData("'😀'", "Invalid character literal")]
    public void MalformedCharacterLiteral_ReportsOneErrorAndRecovers(string text, string message)
    {
        var (tokens, lexer) = Tokenize(text + " x");

        Assert.Equal(message, Assert.Single(lexer.Diagnostics).Message);
        Assert.Equal([TokenKind.CharacterLiteral, TokenKind.Identifier, TokenKind.EndOfFile], tokens.Select(t => t.Kind));
    }
}
