using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

public sealed class TokenCursorTests
{
    private static TokenCursor CursorOver(string source) => new([.. new Silk.Compiler.Lexer.Lexer(SourceText.From(source)).Tokenize()]);

    [Fact]
    public void Advance_StopsAtTheEndOfTheFile()
    {
        var cursor = CursorOver("a");

        Assert.Equal("a", cursor.Advance().Value);
        Assert.Equal(TokenKind.EndOfFile, cursor.Advance().Kind);
        Assert.Equal(1, cursor.Position);
        Assert.True(cursor.IsAtEnd);
    }

    [Fact]
    public void Peek_FindsTheEndOfTheFileBeforeAndAfterTheTokens()
    {
        var cursor = CursorOver("a b");

        Assert.Equal([TokenKind.EndOfFile, TokenKind.EndOfFile], new[] { cursor.Peek(-1).Kind, cursor.Peek(9).Kind });
        Assert.Equal("b", cursor.Peek(1).Value);
        Assert.Equal(0, cursor.Position);
    }

    [Theory]
    [InlineData("(a [b] {c}) d", 9)]
    [InlineData("a b", 1)]
    [InlineData("(a b", 1)]
    [InlineData("(a]) b", 4)]
    [InlineData("(a", 1)]
    [InlineData("", 0)]
    public void AdvancePastBrackets_SkipsOneTokenOrAClosedPair(string source, int expected)
    {
        var cursor = CursorOver(source);

        cursor.AdvancePastBrackets();

        Assert.Equal(expected, cursor.Position);
    }

    [Fact]
    public void PeekPastBrackets_StartsAtTheOffsetAndStaysWhereItIs()
    {
        var cursor = CursorOver("a (b [c]) (");
        cursor.Advance();

        Assert.Equal([6, 2, 5, 7, 7], new[] { 0, 1, 2, 6, 7 }.Select(cursor.PeekPastBrackets));
        Assert.Equal(1, cursor.Position);
    }

    [Theory]
    [InlineData("a->b", 1, true)]
    [InlineData("a - > b", 1, false)]
    [InlineData("a-> b", 0, false)]
    [InlineData("a -", 1, false)]
    public void IsAtSequence_NeedsTokensThatTouch(string source, int offset, bool expected)
        => Assert.Equal(expected, CursorOver(source).IsAtSequence([TokenKind.Minus, TokenKind.GreaterThan], offset));

    [Fact]
    public void Tokens_KnowWhatIsBetweenThemAndTheOneBefore()
    {
        var cursor = CursorOver("ab(c /**/ d\ne");

        Assert.Equal([false, true, true, false, false], Enumerable.Range(0, 5).Select(cursor.IsAttachedToPrevious));
        Assert.Equal([false, false, false, false, true], Enumerable.Range(0, 5).Select(cursor.IsAtStartOfLine));
    }

    [Fact]
    public void BracketDepth_IsThatOfTheCurrentToken()
    {
        var cursor = CursorOver("(a [b])");
        List<int> depths = [cursor.BracketDepth];
        while (!cursor.IsAtEnd)
        {
            cursor.Advance();
            depths.Add(cursor.BracketDepth);
        }

        Assert.Equal([0, 1, 1, 2, 2, 1, 0], depths);
    }

    [Theory]
    [InlineData("{ ( }", false)]
    [InlineData("{ { }", true)]
    [InlineData("{ } }", true)]
    public void HasUnmatchedBrace_IgnoresOtherBrackets(string source, bool expected)
        => Assert.Equal(expected, CursorOver(source).HasUnmatchedBrace);

    [Fact]
    public void ReturnTo_GoesBackOnly()
    {
        var cursor = CursorOver("a b c");
        cursor.Advance();
        cursor.Advance();

        cursor.ReturnTo(1);

        Assert.Equal("b", cursor.Current.Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => cursor.ReturnTo(2));
    }

    [Fact]
    public void TokensFrom_EndsBeforeTheCurrentToken()
    {
        var cursor = CursorOver("a bc d");
        cursor.Advance();
        cursor.Advance();

        Assert.Equal(["a", "bc"], cursor.TokensFrom(0).Select(static token => token.Value));
        Assert.Equal(new TextSpan(0, 4), cursor.SpanFrom(0));
        Assert.Empty(cursor.TokensFrom(2));
        Assert.Equal(new TextSpan(5, 0), cursor.SpanFrom(2));
    }
}
