using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public sealed class LexerOperatorTests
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
    public void SingleCharOperator_IsRecognized(string op, Enum expectedKind)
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
    public void Punctuation_IsRecognized(string punct, Enum expectedKind)
    {
        var tokens = Tokenize(punct);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(expectedKind, tokens[0].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[1].Kind);
    }

    [Theory]
    [InlineData("?.", TokenKind.QuestionDot)]
    [InlineData("??", TokenKind.QuestionQuestion)]
    [InlineData("?[", TokenKind.QuestionOpenBracket)]
    public void QuestionCompound_IsOneToken(string op, Enum expectedKind)
    {
        var tokens = Tokenize(op);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(expectedKind, tokens[0].Kind);
        Assert.Equal(new TextSpan(0, 2), tokens[0].Span);
    }

    [Theory]
    [InlineData("? .", TokenKind.Dot)]
    [InlineData("? :", TokenKind.Colon)]
    [InlineData("? ?", TokenKind.Question)]
    [InlineData("? [", TokenKind.OpenBracket)]
    public void QuestionAndASeparatedCharacter_AreTwoTokens(string text, Enum secondKind)
    {
        var tokens = Tokenize(text);

        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.Question, tokens[0].Kind);
        Assert.Equal(secondKind, tokens[1].Kind);
    }

    [Fact]
    public void QuestionCompounds_AreFormedByMaximalMunch()
    {
        // 'a?b:c' has no compound; 'a?.b??c?[i]' has three.
        Assert.Equal(
            [TokenKind.Identifier, TokenKind.Question, TokenKind.Identifier, TokenKind.Colon, TokenKind.Identifier, TokenKind.EndOfFile],
            Tokenize("a?b:c").Select(t => t.Kind));
        Assert.Equal(
            [TokenKind.Identifier, TokenKind.QuestionDot, TokenKind.Identifier, TokenKind.QuestionQuestion, TokenKind.Identifier,
             TokenKind.QuestionOpenBracket, TokenKind.Identifier, TokenKind.CloseBracket, TokenKind.EndOfFile],
            Tokenize("a?.b??c?[i]").Select(t => t.Kind));
    }

    [Fact]
    public void QuestionColon_IsTwoTokens()
        => Assert.Equal([TokenKind.Question, TokenKind.Colon, TokenKind.EndOfFile], Tokenize("?:").Select(t => t.Kind));

    [Fact]
    public void ThreeQuestions_AreNullCoalescingThenAQuestion()
        => Assert.Equal([TokenKind.QuestionQuestion, TokenKind.Question, TokenKind.EndOfFile], Tokenize("???").Select(t => t.Kind));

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
