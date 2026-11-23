using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// Invariants for <see cref="TokenSpelling"/>, the user-facing spelling of tokens in diagnostics.
/// </summary>
public sealed class TokenSpellingTests
{
    [Fact]
    public void EveryTokenKind_HasASpelling()
    {
        foreach (var kind in Enum.GetValues<TokenKind>())
            Assert.False(string.IsNullOrWhiteSpace(TokenSpelling.Of(kind)), $"{kind} has no spelling.");
    }

    [Fact]
    public void QuotedSpelling_LexesBackToItsKind()
    {
        // Interpolation delimiters only lex as such inside a string.
        TokenKind[] insideStringOnly = [TokenKind.InterpolationStart, TokenKind.InterpolationEnd];

        foreach (var kind in Enum.GetValues<TokenKind>().Except(insideStringOnly))
        {
            var spelling = TokenSpelling.Of(kind);
            if (!spelling.StartsWith('\''))
                continue;

            var tokens = new Silk.Compiler.Lexer.Lexer(SourceText.From(spelling[1..^1])).Tokenize().ToList();

            Assert.Equal([kind, TokenKind.EndOfFile], tokens.Select(t => t.Kind));
        }
    }

    [Theory]
    [InlineData(TokenKind.Identifier, "identifier")]
    [InlineData(TokenKind.IntegerLiteral, "integer literal")]
    [InlineData(TokenKind.StringStart, "string")]
    [InlineData(TokenKind.EndOfFile, "end of file")]
    [InlineData(TokenKind.CloseParen, "')'")]
    [InlineData(TokenKind.ClassKeyword, "'class'")]
    public void Spelling_NamesCategoriesInWordsAndQuotesFixedText(Enum kind, string expected)
    {
        Assert.Equal(expected, TokenSpelling.Of((TokenKind)kind));
    }

    [Fact]
    public void FoundToken_IsQuotedFromSource()
    {
        var source = SourceText.From("let count");
        var token = new Token(TokenKind.Identifier, new TextSpan(4, 5), "count", [], []);

        Assert.Equal("'count'", TokenSpelling.Of(token, source));
    }

    [Fact]
    public void FoundZeroWidthToken_IsDescribedByItsKind()
    {
        var source = SourceText.From("let");
        var token = new Token(TokenKind.EndOfFile, new TextSpan(3, 0), null, [], []);

        Assert.Equal("end of file", TokenSpelling.Of(token, source));
    }

    [Fact]
    public void FoundUnterminatedRawString_IsDescribedByItsKind()
    {
        var source = SourceText.From("\"\"\"abc");
        var token = new Token(TokenKind.Invalid, new TextSpan(0, source.Length), null, [], []);

        Assert.Equal("invalid token", TokenSpelling.Of(token, source));
    }

    [Theory]
    [InlineData(0xD83D)] // half of a surrogate pair
    [InlineData(0x200B)] // zero-width space, a format character
    [InlineData(0x0001)] // control character
    [InlineData(0x00A0)] // no-break space, a space separator
    [InlineData(0x2028)] // line separator
    [InlineData(0x2029)] // paragraph separator
    [InlineData(0x0301)] // combining acute accent, which would join the opening quote
    [InlineData(0x0903)] // spacing combining mark, which would also join it
    [InlineData(0x20DD)] // enclosing mark, which would also join it
    [InlineData(0x0378)] // unassigned
    [InlineData(0xE000)] // private use
    public void FoundTokenThatDoesNotPrint_IsDescribedByItsKind(int character)
    {
        // Built here: a lone surrogate does not survive as an attribute string.
        var text = ((char)character).ToString();
        var source = SourceText.From(text);
        var token = new Token(TokenKind.Invalid, new TextSpan(0, text.Length), null, [], []);

        Assert.Equal("invalid token", TokenSpelling.Of(token, source));
    }

    [Fact]
    public void FoundStringPieces_AreDescribedByTheirKind()
    {
        var source = SourceText.From("\"it's text ${y}\"");
        var content = new Token(TokenKind.StringContent, new TextSpan(1, 10), "it's text ", [], []);
        var end = new Token(TokenKind.StringEnd, new TextSpan(15, 1), null, [], []);

        Assert.Equal("string text", TokenSpelling.Of(content, source));
        Assert.Equal("end of string", TokenSpelling.Of(end, source));
    }

    [Fact]
    public void FoundInterpolationEnd_IsQuotedUnlessTheStringEndedThere()
    {
        // The lexer ends a '${' left open at its line break in a zero-length '}'.
        var source = SourceText.From("\"${y}\" \"${y");
        var written = new Token(TokenKind.InterpolationEnd, new TextSpan(4, 1), null, [], []);
        var supplied = new Token(TokenKind.InterpolationEnd, new TextSpan(11, 0), null, [], []);

        Assert.Equal("'}'", TokenSpelling.Of(written, source));
        Assert.Equal("end of string", TokenSpelling.Of(supplied, source));
    }
}
