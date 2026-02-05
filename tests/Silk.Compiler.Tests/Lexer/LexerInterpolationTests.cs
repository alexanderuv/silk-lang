using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public class LexerInterpolationTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Fact]
    public void SimpleInterpolation_ProducesCorrectTokens()
    {
        var tokens = Tokenize("\"Hello, $name!\"");

        // StringStart, StringContent("Hello, "), InterpolatedIdentifier(name), StringContent("!"), StringEnd, EOF
        Assert.Equal(6, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("Hello, ", tokens[1].Value);
        Assert.Equal(TokenKind.InterpolatedIdentifier, tokens[2].Kind);
        Assert.Equal("name", tokens[2].Value);
        Assert.Equal(TokenKind.StringContent, tokens[3].Kind);
        Assert.Equal("!", tokens[3].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[4].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[5].Kind);
    }

    [Fact]
    public void ExpressionInterpolation_ProducesCorrectTokens()
    {
        var tokens = Tokenize("\"Result: ${a + b}\"");

        // StringStart, StringContent("Result: "), InterpolationStart, Identifier(a), Plus, Identifier(b), InterpolationEnd, StringEnd, EOF
        Assert.Equal(9, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("Result: ", tokens[1].Value);
        Assert.Equal(TokenKind.InterpolationStart, tokens[2].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[3].Kind);
        Assert.Equal(TokenKind.Plus, tokens[4].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[5].Kind);
        Assert.Equal(TokenKind.InterpolationEnd, tokens[6].Kind);
        Assert.Equal(TokenKind.StringEnd, tokens[7].Kind);
    }

    [Fact]
    public void InterpolationOnly_ProducesCorrectTokens()
    {
        var tokens = Tokenize("\"$x\"");

        // StringStart, InterpolatedIdentifier(x), StringEnd, EOF
        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.InterpolatedIdentifier, tokens[1].Kind);
        Assert.Equal("x", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Fact]
    public void NestedBracketsInInterpolation_HandledCorrectly()
    {
        var tokens = Tokenize("\"${items[0]}\"");

        // StringStart, InterpolationStart, Identifier, OpenBracket, IntegerLiteral, CloseBracket, InterpolationEnd, StringEnd, EOF
        Assert.Equal(9, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.InterpolationStart, tokens[1].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[2].Kind);
        Assert.Equal(TokenKind.OpenBracket, tokens[3].Kind);
        Assert.Equal(TokenKind.IntegerLiteral, tokens[4].Kind);
        Assert.Equal(TokenKind.CloseBracket, tokens[5].Kind);
        Assert.Equal(TokenKind.InterpolationEnd, tokens[6].Kind);
        Assert.Equal(TokenKind.StringEnd, tokens[7].Kind);
    }

    [Fact]
    public void MultipleInterpolations_HandleCorrectly()
    {
        var tokens = Tokenize("\"$a and $b\"");

        // StringStart, InterpolatedIdentifier(a), StringContent(" and "), InterpolatedIdentifier(b), StringEnd, EOF
        Assert.Equal(6, tokens.Count);
        Assert.Equal(TokenKind.InterpolatedIdentifier, tokens[1].Kind);
        Assert.Equal("a", tokens[1].Value);
        Assert.Equal(TokenKind.StringContent, tokens[2].Kind);
        Assert.Equal(" and ", tokens[2].Value);
        Assert.Equal(TokenKind.InterpolatedIdentifier, tokens[3].Kind);
        Assert.Equal("b", tokens[3].Value);
    }

    [Fact]
    public void DollarFollowedByNonIdentifier_IsLiteralDollar()
    {
        var tokens = Tokenize("\"$5\"");

        // Non-identifier after $ means $ is literal, uses uniform multi-token format
        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("$5", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Fact]
    public void NestedBracesInInterpolation_HandledCorrectly()
    {
        var tokens = Tokenize("\"${func { x }}\"");

        // Handles nested braces inside ${...}
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.InterpolationStart, tokens[1].Kind);
        // func, {, x, }, InterpolationEnd, StringEnd
        Assert.Contains(tokens, t => t.Kind == TokenKind.OpenBrace);
        Assert.Contains(tokens, t => t.Kind == TokenKind.InterpolationEnd);
        Assert.Contains(tokens, t => t.Kind == TokenKind.StringEnd);
    }

    [Fact]
    public void EmptyExpressionInterpolation_IsValid()
    {
        var tokens = Tokenize("\"${}\"");

        // StringStart, InterpolationStart, InterpolationEnd, StringEnd, EOF
        Assert.Equal(5, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.InterpolationStart, tokens[1].Kind);
        Assert.Equal(TokenKind.InterpolationEnd, tokens[2].Kind);
        Assert.Equal(TokenKind.StringEnd, tokens[3].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[4].Kind);
    }

    [Fact]
    public void StringWithNoInterpolation_UsesUniformFormat()
    {
        var tokens = Tokenize("\"no interpolation\"");

        // All strings use uniform multi-token format
        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("no interpolation", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Fact]
    public void EscapedDollarInString_IsLiteralDollar()
    {
        var tokens = Tokenize("\"\\$not interpolation\"");

        // Escaped $ should be literal, uses uniform multi-token format
        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("$not interpolation", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }
}
