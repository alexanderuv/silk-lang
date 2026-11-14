using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public sealed class LexerCommentTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Fact]
    public void LineComment_IsCapturedAsLeadingTrivia()
    {
        var tokens = Tokenize("// comment\ncode");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal(2, tokens[0].LeadingTrivia.Length);
        Assert.Equal(SyntaxTriviaKind.SingleLineComment, tokens[0].LeadingTrivia[0].Kind);
        Assert.Equal(SyntaxTriviaKind.EndOfLine, tokens[0].LeadingTrivia[1].Kind);
    }

    [Fact]
    public void BlockComment_IsCapturedAsTrivia()
    {
        var tokens = Tokenize("/* comment */ code");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal(2, tokens[0].LeadingTrivia.Length);
        Assert.Equal(SyntaxTriviaKind.MultiLineComment, tokens[0].LeadingTrivia[0].Kind);
    }

    [Fact]
    public void NestedBlockComment_IsCapturedAsSingleTrivia()
    {
        var tokens = Tokenize("/* outer /* nested */ outer */ code");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal(2, tokens[0].LeadingTrivia.Length);
        Assert.Equal(SyntaxTriviaKind.MultiLineComment, tokens[0].LeadingTrivia[0].Kind);
    }

    [Fact]
    public void TrailingComment_IsCapturedAsTrailingTrivia()
    {
        var tokens = Tokenize("code // trailing");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal(2, tokens[0].TrailingTrivia.Length);
        Assert.Equal(SyntaxTriviaKind.Whitespace, tokens[0].TrailingTrivia[0].Kind);
        Assert.Equal(SyntaxTriviaKind.SingleLineComment, tokens[0].TrailingTrivia[1].Kind);
    }

    [Fact]
    public void Whitespace_IsCapturedAsTrivia()
    {
        var tokens = Tokenize("   code");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Single(tokens[0].LeadingTrivia);
        Assert.Equal(SyntaxTriviaKind.Whitespace, tokens[0].LeadingTrivia[0].Kind);
    }

    [Fact]
    public void MixedTrivia_IsPreserved()
    {
        var tokens = Tokenize("// comment\n   /* block */ code");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.True(tokens[0].LeadingTrivia.Length >= 4);
    }

    [Fact]
    public void NewlineEndsTrailingTrivia()
    {
        var tokens = Tokenize("a \nb");

        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);

        // Trailing trivia includes whitespace and newline (newline ends the trailing trivia)
        Assert.Equal(2, tokens[0].TrailingTrivia.Length);
        Assert.Equal(SyntaxTriviaKind.Whitespace, tokens[0].TrailingTrivia[0].Kind);
        Assert.Equal(SyntaxTriviaKind.EndOfLine, tokens[0].TrailingTrivia[1].Kind);
    }

    [Fact]
    public void DeeplyNestedComment_IsHandled()
    {
        var tokens = Tokenize("/* /* /* deep */ */ */ code");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
    }

    [Fact]
    public void CommentInsideString_IsNotTrivia()
    {
        var tokens = Tokenize("\"// not a comment\"");

        // StringStart, StringContent, StringEnd, EOF
        Assert.Equal(4, tokens.Count);
        Assert.Equal(TokenKind.StringStart, tokens[0].Kind);
        Assert.Equal(TokenKind.StringContent, tokens[1].Kind);
        Assert.Equal("// not a comment", tokens[1].Value);
        Assert.Equal(TokenKind.StringEnd, tokens[2].Kind);
    }

    [Fact]
    public void EmptyBlockComment_IsValid()
    {
        var tokens = Tokenize("/**/ code");

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
    }
}
