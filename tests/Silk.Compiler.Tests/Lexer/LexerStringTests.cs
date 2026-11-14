using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public sealed class LexerStringTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Fact]
    public void EmptyString_IsParsedCorrectly()
    {
        var tokens = Tokenize("\"\"");

        // StringStart, StringEnd, EOF
        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringEnd, tokens[1].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[2].Kind);
    }

    [Fact]
    public void SimpleString_IsParsedCorrectly()
    {
        var tokens = Tokenize("\"hello\"");

        // StringStart, StringContent, StringEnd, EOF
        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("hello", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[3].Kind);
    }

    [Fact]
    public void StringWithSpaces_IsParsedCorrectly()
    {
        var tokens = Tokenize("\"hello world\"");

        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("hello world", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Theory]
    [InlineData("\"\\n\"", "\n")]
    [InlineData("\"\\r\"", "\r")]
    [InlineData("\"\\t\"", "\t")]
    [InlineData("\"\\\\\"", "\\")]
    [InlineData("\"\\\"\"", "\"")]
    [InlineData("\"\\'\"", "'")]
    [InlineData("\"\\0\"", "\0")]
    [InlineData("\"\\b\"", "\b")]
    [InlineData("\"\\f\"", "\f")]
    public void EscapeSequence_IsParsedCorrectly(string text, string expected)
    {
        var tokens = Tokenize(text);

        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal(expected, tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Fact]
    public void StringWithMultipleEscapes_IsParsedCorrectly()
    {
        var tokens = Tokenize("\"hello\\nworld\\ttab\"");

        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("hello\nworld\ttab", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Fact]
    public void RawString_IsParsedCorrectly()
    {
        var tokens = Tokenize("\"\"\"raw string\"\"\"");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.RawStringLiteral, tokens[0].Kind);
        Assert.Equal("raw string", tokens[0].Value);
    }

    [Fact]
    public void RawStringWithNewlines_PreservesContent()
    {
        var tokens = Tokenize("\"\"\"line1\nline2\"\"\"");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.RawStringLiteral, tokens[0].Kind);
        Assert.Equal("line1\nline2", tokens[0].Value);
    }

    [Fact]
    public void RawStringWithQuotes_PreservesContent()
    {
        var tokens = Tokenize("\"\"\"contains \"quotes\" inside\"\"\"");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.RawStringLiteral, tokens[0].Kind);
        Assert.Equal("contains \"quotes\" inside", tokens[0].Value);
    }

    [Fact]
    public void CharacterLiteral_IsParsedCorrectly()
    {
        var tokens = Tokenize("'a'");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.CharacterLiteral, tokens[0].Kind);
        Assert.Equal('a', tokens[0].Value);
    }

    [Fact]
    public void CharacterLiteralWithEscape_IsParsedCorrectly()
    {
        var tokens = Tokenize("'\\n'");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.CharacterLiteral, tokens[0].Kind);
        Assert.Equal('\n', tokens[0].Value);
    }

    [Fact]
    public void MultipleStrings_AreTokenizedSeparately()
    {
        var tokens = Tokenize("\"a\" \"b\"");

        // StringStart, StringContent(a), StringEnd, StringStart, StringContent(b), StringEnd, EOF
        Assert.Equal(7, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("a", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
        Assert.Equal(TokenKind.StringStart, tokens[3].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[4].Kind);
        Assert.Equal("b", tokens[4].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[5].Kind);
    }
}
