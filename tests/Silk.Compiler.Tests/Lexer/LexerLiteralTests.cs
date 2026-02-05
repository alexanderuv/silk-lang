using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public class LexerLiteralTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1", 1)]
    [InlineData("42", 42)]
    [InlineData("123", 123)]
    [InlineData("999999", 999999)]
    public void DecimalInteger_IsParsedCorrectly(string text, int expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Theory]
    [InlineData("0L", 0L)]
    [InlineData("123L", 123L)]
    [InlineData("123l", 123L)]
    [InlineData("9999999999L", 9999999999L)]
    public void LongInteger_IsParsedCorrectly(string text, long expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.LongLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Theory]
    [InlineData("0xFF", 255)]
    [InlineData("0XFF", 255)]
    [InlineData("0x0", 0)]
    [InlineData("0x10", 16)]
    [InlineData("0xABCD", 0xABCD)]
    [InlineData("0xabcd", 0xABCD)]
    public void HexInteger_IsParsedCorrectly(string text, int expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Theory]
    [InlineData("0b0", 0)]
    [InlineData("0B0", 0)]
    [InlineData("0b1", 1)]
    [InlineData("0b1010", 10)]
    [InlineData("0b11111111", 255)]
    public void BinaryInteger_IsParsedCorrectly(string text, int expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Theory]
    [InlineData("3.14", 3.14)]
    [InlineData("0.5", 0.5)]
    [InlineData("123.456", 123.456)]
    [InlineData("0.0", 0.0)]
    public void DoubleLiteral_IsParsedCorrectly(string text, double expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.DoubleLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Theory]
    [InlineData("3.14f", 3.14f)]
    [InlineData("0.5F", 0.5f)]
    [InlineData("123.456f", 123.456f)]
    public void FloatLiteral_IsParsedCorrectly(string text, float expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.FloatLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Theory]
    [InlineData("1e10", 1e10)]
    [InlineData("1E10", 1e10)]
    [InlineData("1e+10", 1e10)]
    [InlineData("1e-10", 1e-10)]
    [InlineData("2.5e3", 2500.0)]
    public void ScientificNotation_IsParsedCorrectly(string text, double expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.DoubleLiteral, tokens[0].Kind);
        Assert.Equal(expected, tokens[0].Value);
    }

    [Fact]
    public void LargeIntegerOverflowsToLong()
    {
        var tokens = Tokenize("3000000000");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.LongLiteral, tokens[0].Kind);
        Assert.Equal(3000000000L, tokens[0].Value);
    }

    [Fact]
    public void MultipleNumbers_AreTokenizedSeparately()
    {
        var tokens = Tokenize("1 2 3");

        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[0].Kind);
        Assert.Equal(1, tokens[0].Value);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[1].Kind);
        Assert.Equal(2, tokens[1].Value);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[2].Kind);
        Assert.Equal(3, tokens[2].Value);
    }

    [Fact]
    public void NumberFollowedByDotNotDigit_IsSeparateTokens()
    {
        var tokens = Tokenize("42.method");

        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[0].Kind);
        Assert.Equal(42, tokens[0].Value);
        Assert.Equal(TokenKind.Dot, tokens[1].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[2].Kind);
    }
}
