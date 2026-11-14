using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public sealed class LexerErrorTests
{
    private static (List<Token> Tokens, DiagnosticBag Diagnostics) TokenizeWithDiagnostics(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        var tokens = lexer.Tokenize().ToList();
        return (tokens, lexer.Diagnostics);
    }

    [Fact]
    public void InvalidCharacter_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("#invalid");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Invalid character"));
    }

    [Fact]
    public void InvalidCharacter_ContinuesTokenizing()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("#valid");

        // Should have Invalid, Identifier, EOF
        Assert.Equal(3, tokens.Count);
        Assert.Equal(TokenKind.Invalid, tokens[0].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[1].Kind);
    }

    [Fact]
    public void UnterminatedString_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("\"hello");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Unterminated string"));
    }

    [Fact]
    public void UnterminatedBlockComment_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("/* comment");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Unterminated block comment"));
    }

    [Fact]
    public void InvalidEscapeSequence_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("\"\\q\"");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Invalid escape sequence"));
    }

    [Fact]
    public void MultipleErrors_AreAllReported()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("# $ %% valid");

        // Multiple invalid characters should be reported
        Assert.True(diagnostics.Count >= 2);
    }

    [Fact]
    public void ErrorRecovery_ContinuesAfterError()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("# let x = 5");

        // Should find: Invalid, let, x, =, 5, EOF
        Assert.Contains(tokens, t => t.Kind == TokenKind.LetKeyword);
        Assert.Contains(tokens, t => t.Kind == TokenKind.Identifier);
        Assert.Contains(tokens, t => t.Kind == TokenKind.IntegerLiteral);
    }

    [Fact]
    public void DollarOutsideString_ProducesError()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("$name");

        Assert.True(diagnostics.HasErrors);
        Assert.Equal(TokenKind.Invalid, tokens[0].Kind);
    }

    [Fact]
    public void UnterminatedRawString_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("\"\"\"unterminated");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Unterminated string"));
    }

    [Fact]
    public void DiagnosticHasCorrectSeverity()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("#");

        Assert.NotEmpty(diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, diagnostics.First().Severity);
    }

    [Fact]
    public void DiagnosticHasCorrectSpan()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("valid#invalid");

        var diagnostic = diagnostics.First();
        Assert.Equal(5, diagnostic.Span.Start);
        Assert.Equal(1, diagnostic.Span.Length);
    }

    [Fact]
    public void ValidCode_HasNoErrors()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("let x = 5");

        Assert.False(diagnostics.HasErrors);
        Assert.Equal(0, diagnostics.Count);
    }
}
