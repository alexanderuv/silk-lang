using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public sealed class LexerPositionTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Fact]
    public void FirstToken_HasCorrectPosition()
    {
        var source = SourceText.From("hello");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        Assert.Equal(0, tokens[0].Span.Start);
        Assert.Equal(5, tokens[0].Span.Length);
    }

    [Fact]
    public void SecondToken_HasCorrectPosition()
    {
        var source = SourceText.From("ab cd");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        Assert.Equal(0, tokens[0].Span.Start);
        Assert.Equal(2, tokens[0].Span.Length);
        Assert.Equal(3, tokens[1].Span.Start);
        Assert.Equal(2, tokens[1].Span.Length);
    }

    [Fact]
    public void TokenOnSecondLine_HasCorrectSpan()
    {
        var source = SourceText.From("first\nsecond");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        // "first" at 0, "second" at 6
        Assert.Equal(0, tokens[0].Span.Start);
        Assert.Equal(6, tokens[1].Span.Start);
    }

    [Fact]
    public void LineAndColumn_AreComputedCorrectly()
    {
        var source = SourceText.From("first\nsecond");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        // First token is on line 1
        var (line1, col1) = source.GetLineAndColumn(tokens[0].Span.Start);
        Assert.Equal(1, line1);
        Assert.Equal(1, col1);

        // Second token is on line 2
        var (line2, col2) = source.GetLineAndColumn(tokens[1].Span.Start);
        Assert.Equal(2, line2);
        Assert.Equal(1, col2);
    }

    [Fact]
    public void ColumnPosition_IsCorrect()
    {
        var source = SourceText.From("  abc");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        var (line, column) = source.GetLineAndColumn(tokens[0].Span.Start);
        Assert.Equal(1, line);
        Assert.Equal(3, column); // 1-based, so position 2 is column 3
    }

    [Fact]
    public void MultiLineCode_HasCorrectPositions()
    {
        var source = SourceText.From("line1\nline2\nline3");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        Assert.Equal(3, tokens.Count - 1); // Excluding EOF

        var (line3, col3) = source.GetLineAndColumn(tokens[2].Span.Start);
        Assert.Equal(3, line3);
        Assert.Equal(1, col3);
    }

    [Fact]
    public void UnicodeCharacters_DontAffectColumnCounting()
    {
        var source = SourceText.From("café x");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        // café is 4 characters, then space, then x at position 5
        var (line, column) = source.GetLineAndColumn(tokens[1].Span.Start);
        Assert.Equal(1, line);
        Assert.Equal(6, column); // café(4) + space(1) + 1 = column 6
    }

    [Fact]
    public void EmptySource_HasEofAtPosition0()
    {
        var source = SourceText.From("");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        Assert.Single(tokens);
        Assert.Equal(TokenKind.EndOfFile, tokens[0].Kind);
        Assert.Equal(0, tokens[0].Span.Start);
    }

    [Fact]
    public void String_SpansAreCorrect()
    {
        var tokens = Tokenize("\"hello\"");

        // StringStart covers opening quote
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(0, tokens[0].Span.Start);
        Assert.Equal(1, tokens[0].Span.Length);

        // StringContent covers the content
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal(1, tokens[1].Span.Start);
        Assert.Equal(5, tokens[1].Span.Length);

        // StringEnd covers closing quote
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
        Assert.Equal(6, tokens[2].Span.Start);
        Assert.Equal(1, tokens[2].Span.Length);
    }

    [Fact]
    public void Operator_HasCorrectSpan()
    {
        var tokens = Tokenize("a + b");

        Assert.Equal(2, tokens[1].Span.Start);
        Assert.Equal(1, tokens[1].Span.Length);
    }

    [Fact]
    public void WindowsLineEndings_AreNormalized()
    {
        var source = SourceText.From("first\r\nsecond");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        // After normalization, \r\n becomes \n, so "second" is at position 6
        var (line, column) = source.GetLineAndColumn(tokens[1].Span.Start);
        Assert.Equal(2, line);
        Assert.Equal(1, column);
    }

    [Fact]
    public void DiagnosticPosition_MatchesSourceLocation()
    {
        var source = SourceText.From("valid #");
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();

        Assert.True(lexer.Diagnostics.HasErrors);
        var diagnostic = lexer.Diagnostics.First();

        var (line, column) = source.GetLineAndColumn(diagnostic.Span.Start);
        Assert.Equal(1, line);
        Assert.Equal(7, column); // # is at position 6, column 7
    }
}
