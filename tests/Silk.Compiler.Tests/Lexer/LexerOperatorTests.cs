using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public class LexerOperatorTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Theory]
    [InlineData("+", TokenKind.Plus)]
    [InlineData("-", TokenKind.Minus)]
    [InlineData("*", TokenKind.Star)]
    [InlineData("/", TokenKind.Slash)]
    [InlineData("%", TokenKind.Percent)]
    [InlineData("=", TokenKind.Equals)]
    [InlineData("<", TokenKind.LessThan)]
    [InlineData(">", TokenKind.GreaterThan)]
    [InlineData("&", TokenKind.Ampersand)]
    [InlineData("|", TokenKind.Pipe)]
    [InlineData("!", TokenKind.Bang)]
    [InlineData("?", TokenKind.Question)]
    [InlineData(".", TokenKind.Dot)]
    [InlineData("\\", TokenKind.Backslash)]
    [InlineData("~", TokenKind.Tilde)]
    [InlineData("^", TokenKind.Caret)]
    public void SingleCharOperator_IsRecognized(string op, TokenKind expectedKind)
    {
        var tokens = Tokenize(op);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(expectedKind, tokens[0].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[1].Kind);
    }

    [Theory]
    [InlineData("(", TokenKind.OpenParen)]
    [InlineData(")", TokenKind.CloseParen)]
    [InlineData("{", TokenKind.OpenBrace)]
    [InlineData("}", TokenKind.CloseBrace)]
    [InlineData("[", TokenKind.OpenBracket)]
    [InlineData("]", TokenKind.CloseBracket)]
    [InlineData(",", TokenKind.Comma)]
    [InlineData(":", TokenKind.Colon)]
    [InlineData(";", TokenKind.Semicolon)]
    [InlineData("@", TokenKind.At)]
    public void Punctuation_IsRecognized(string punct, TokenKind expectedKind)
    {
        var tokens = Tokenize(punct);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(expectedKind, tokens[0].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[1].Kind);
    }

    [Fact]
    public void ConsecutiveOperators_AreIndividualTokens()
    {
        var tokens = Tokenize("++");

        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.Plus, tokens[0].Kind);
        Assert.Equal(TokenKind.Plus, tokens[1].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[2].Kind);
    }

    [Fact]
    public void MixedOperators_AreIndividualTokens()
    {
        var tokens = Tokenize("==");

        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.Equals, tokens[0].Kind);
        Assert.Equal(TokenKind.Equals, tokens[1].Kind);
    }

    [Fact]
    public void ArrowLikeOperators_AreIndividualTokens()
    {
        var tokens = Tokenize("->");

        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.Minus, tokens[0].Kind);
        Assert.Equal(TokenKind.GreaterThan, tokens[1].Kind);
    }

    [Fact]
    public void OperatorsWithIdentifiers_AreSeparated()
    {
        var tokens = Tokenize("a+b");

        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal(TokenKind.Plus, tokens[1].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[2].Kind);
    }

    [Fact]
    public void GenericClosing_HandledCorrectly()
    {
        var tokens = Tokenize(">>");

        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.GreaterThan, tokens[0].Kind);
        Assert.Equal(TokenKind.GreaterThan, tokens[1].Kind);
    }

    [Fact]
    public void ComplexExpression_TokenizedCorrectly()
    {
        var tokens = Tokenize("(a + b) * c");

        Assert.Equal(8, tokens.Count);
        Assert.Equal(TokenKind.OpenParen, tokens[0].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[1].Kind);
        Assert.Equal(TokenKind.Plus, tokens[2].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[3].Kind);
        Assert.Equal(TokenKind.CloseParen, tokens[4].Kind);
        Assert.Equal(TokenKind.Star, tokens[5].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[6].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[7].Kind);
    }
}
