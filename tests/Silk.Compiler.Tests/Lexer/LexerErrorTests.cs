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

    [Theory]
    [InlineData("😀", 0)]
    [InlineData("a 😀 b", 2)]
    [InlineData("\"${😀}\"", 3)]
    public void InvalidCharacterOfTwoCodeUnits_IsOneInvalidToken(string source, int start)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics(source);

        AssertDiagnostic(Assert.Single(diagnostics), "Invalid character '😀'", start, length: 2);
        Assert.Equal(new TextSpan(start, 2), Assert.Single(tokens, static t => t.Kind == TokenKind.Invalid).Span);
    }

    [Fact]
    public void LoneSurrogates_AreInvalidCharactersOfTheirOwn()
    {
        // Two high halves, then a low half before a high one: none of them form a pair.
        // Built here: a lone surrogate does not survive as an attribute string.
        const string source = "\uD83D\uD83D \uDE00\uD83D";

        var (tokens, diagnostics) = TokenizeWithDiagnostics(source);

        TextSpan[] expected = [new(0, 1), new(1, 1), new(3, 1), new(4, 1)];
        Assert.Equal(expected, diagnostics.Select(static d => d.Span));
        Assert.Equal(expected, tokens.Where(static t => t.Kind == TokenKind.Invalid).Select(static t => t.Span));
    }

    [Fact]
    public void UnterminatedString_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("\"hello");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Unterminated string"));
    }

    [Theory]
    [InlineData("/* comment")]
    [InlineData("func F() { } /* x\nfunc G() { }")]
    [InlineData("a\n/* x /* y */")]
    [InlineData("\"\"\"${a /* x\n}\"\"\"")]
    public void UnterminatedBlockComment_IsAnInvalidTokenOverTheRestOfTheFile(string source)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics(source);

        var comment = TextSpan.FromBounds(source.IndexOf("/*", StringComparison.Ordinal), source.Length);
        Assert.Equal(comment, Assert.Single(tokens, static t => t.Kind == TokenKind.Invalid).Span);
        Assert.Equal(comment, Assert.Single(diagnostics, static d => d.Message == "Unterminated block comment").Span);
        Assert.DoesNotContain(
            tokens.SelectMany(static t => t.LeadingTrivia.Concat(t.TrailingTrivia)), static t => t.Kind == SyntaxTriviaKind.MultiLineComment);
    }

    [Fact]
    public void InvalidEscapeSequence_ProducesDiagnostic()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("\"\\q\"");

        Assert.True(diagnostics.HasErrors);
        Assert.Contains(diagnostics, d => d.Message.Contains("Invalid escape sequence"));
    }

    [Theory]
    [InlineData("\"\\😀\"", 1)]
    [InlineData("\"a $b \\😀 c\"", 6)]
    [InlineData("\"\"\"${\"\\😀\"}\"\"\"", 6)]
    [InlineData("'\\😀'", 1)]
    public void InvalidEscapeOfACharacterOfTwoCodeUnits_IsReportedWhole(string source, int start)
    {
        var (_, diagnostics) = TokenizeWithDiagnostics(source);

        AssertDiagnostic(Assert.Single(diagnostics), "Invalid escape sequence '\\😀'", start, length: 3);
    }

    [Fact]
    public void InvalidEscapeOfACharacterOfTwoCodeUnits_IsLeftOutOfTheContentWhole()
    {
        var (tokens, _) = TokenizeWithDiagnostics("\"a\\😀b\"");

        Assert.Equal("ab", Assert.Single(tokens, static t => t.Kind == TokenKind.StringContent).Value);
    }

    [Theory]
    [InlineData('"')]
    [InlineData('\'')]
    public void InvalidEscapeOfALoneSurrogate_IsReportedAsItIs(char quote)
    {
        // Built here: a lone surrogate does not survive as an attribute string.
        var (_, diagnostics) = TokenizeWithDiagnostics($"{quote}\\\uD83D{quote}");

        AssertDiagnostic(Assert.Single(diagnostics), "Invalid escape sequence '\\\uD83D'", start: 1, length: 2);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void BackslashAtEndOfLine_InString_IsReportedAndLexingResumesOnTheNextLine(string newline)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics($"\"a\\{newline}x");

        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Invalid escape sequence '\\'", start: 2, length: 1),
            d => AssertDiagnostic(d, "Unterminated string literal", start: 1, length: 2));
        Assert.Equal(
            [TokenKind.StringStart, TokenKind.StringContent, TokenKind.StringEnd, TokenKind.Identifier, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Equal(new TextSpan(3, 0), tokens[2].Span);
        Assert.Equal("x", tokens[3].Value);
    }

    [Fact]
    public void BackslashAtEndOfFile_InString_IsReported()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("\"a\\");

        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Invalid escape sequence '\\'", start: 2, length: 1),
            d => AssertDiagnostic(d, "Unterminated string literal", start: 1, length: 2));
        Assert.Equal(
            [TokenKind.StringStart, TokenKind.StringContent, TokenKind.StringEnd, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Equal(new TextSpan(3, 0), tokens[2].Span);
    }

    [Theory]
    [InlineData("\"ab", 1, 2)]
    [InlineData("\"$a", 3, 0)]
    [InlineData("\"${a}", 5, 0)]
    [InlineData("\"x$a y", 4, 2)]
    [InlineData("\"${a", 4, 0)]
    [InlineData("\"x${a + b", 9, 0)]
    [InlineData("\"${a // c", 9, 0)]
    [InlineData("\"${ { a", 7, 0)]
    public void UnterminatedString_EndsAtItsLine(string text, int contentStart, int contentLength)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics(text + "\nx");

        // Reported against the string's last content, which follows its last interpolation.
        AssertDiagnostic(Assert.Single(diagnostics), "Unterminated string literal", contentStart, contentLength);
        var stringEnd = Assert.Single(tokens, t => t.Kind == TokenKind.StringEnd);
        Assert.Equal(new TextSpan(text.Length, 0), stringEnd.Span);
        Assert.Contains(stringEnd.TrailingTrivia, t => t.Kind == SyntaxTriviaKind.EndOfLine);
        Assert.Equal([TokenKind.Identifier, TokenKind.EndOfFile], tokens[^2..].Select(t => t.Kind));
    }

    [Theory]
    [InlineData("\"", 1, 0)]
    [InlineData("\"ab", 1, 2)]
    [InlineData("\"$a", 3, 0)]
    [InlineData("\"${a}", 5, 0)]
    [InlineData("\"\"\"${a} b", 7, 2)]
    [InlineData("\"${a", 4, 0)]
    [InlineData("\"\"\"${a", 6, 0)]
    public void UnterminatedString_EndsAtTheEndOfTheFile(string text, int contentStart, int contentLength)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics(text);

        // Reported against the string's last content, which follows its last interpolation.
        AssertDiagnostic(Assert.Single(diagnostics), "Unterminated string literal", contentStart, contentLength);
        var stringEnd = Assert.Single(tokens, t => t.Kind == TokenKind.StringEnd);
        Assert.Equal(new TextSpan(text.Length, 0), stringEnd.Span);
        Assert.Equal(TokenKind.EndOfFile, tokens[^1].Kind);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void UnterminatedInterpolation_EndsWithItsStringAtTheLineBreak(string newline)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics($"\"x${{a{newline}x");

        // One error, for the string; none for the missing '}'.
        AssertDiagnostic(Assert.Single(diagnostics), "Unterminated string literal", start: 5, length: 0);
        Assert.Equal(
            [TokenKind.StringStart, TokenKind.StringContent, TokenKind.InterpolationStart, TokenKind.Identifier,
             TokenKind.InterpolationEnd, TokenKind.StringEnd, TokenKind.Identifier, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Empty(tokens[3].TrailingTrivia);
        Assert.Equal(new TextSpan(5, 0), tokens[4].Span);
        Assert.Equal(new TextSpan(5, 0), tokens[5].Span);
        Assert.Contains(tokens[5].TrailingTrivia, t => t.Kind == SyntaxTriviaKind.EndOfLine);
        Assert.Equal("x", tokens[6].Value);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void BlockComment_InInterpolation_EndsWithItsStringAtTheLineBreak(string newline)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics($"\"${{a /* b{newline}x");

        // The comment cannot carry the string onto the next line, and it is cut off with
        // the string rather than left open, so only the string is reported.
        AssertDiagnostic(Assert.Single(diagnostics), "Unterminated string literal", start: 9, length: 0);
        Assert.Equal(
            [TokenKind.StringStart, TokenKind.InterpolationStart, TokenKind.Identifier,
             TokenKind.InterpolationEnd, TokenKind.StringEnd, TokenKind.Identifier, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Equal(new TextSpan(9, 0), tokens[4].Span);
        Assert.Equal("x", tokens[5].Value);
    }

    [Fact]
    public void BlockComment_InInterpolation_AtTheEndOfTheFile_IsReportedWithItsString()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("let s = \"${a /* b");

        // No later line can close the comment, so it is reported as well as the string.
        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Unterminated block comment", start: 13, length: 4),
            d => AssertDiagnostic(d, "Unterminated string literal", start: 17, length: 0));
        Assert.Equal(
            [TokenKind.InterpolationEnd, TokenKind.StringEnd, TokenKind.EndOfFile],
            tokens[^3..].Select(t => t.Kind));
    }

    [Fact]
    public void UnterminatedInterpolation_EndsWithItsStringAtTheEndOfTheFile()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("let s = \"${a");

        AssertDiagnostic(Assert.Single(diagnostics), "Unterminated string literal", start: 12, length: 0);
        Assert.Equal(
            [TokenKind.InterpolationEnd, TokenKind.StringEnd, TokenKind.EndOfFile],
            tokens[^3..].Select(t => t.Kind));
        Assert.Equal(new TextSpan(12, 0), tokens[^3].Span);
        Assert.Equal(new TextSpan(12, 0), tokens[^2].Span);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void UnterminatedStringInsideAnInterpolation_EndsBothStringsAtTheLineBreak(string newline)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics($"\"${{\"a\\{newline}x");

        // Only the inner string is reported, and nothing is reported past the line.
        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Invalid escape sequence '\\'", start: 5, length: 1),
            d => AssertDiagnostic(d, "Unterminated string literal", start: 4, length: 2));
        Assert.Equal(
            [TokenKind.StringStart, TokenKind.InterpolationStart, TokenKind.StringStart, TokenKind.StringContent,
             TokenKind.StringEnd, TokenKind.InterpolationEnd, TokenKind.StringEnd, TokenKind.Identifier,
             TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Empty(tokens[4].TrailingTrivia);
        Assert.Contains(tokens[6].TrailingTrivia, t => t.Kind == SyntaxTriviaKind.EndOfLine);
        Assert.Equal("x", tokens[7].Value);
    }

    [Theory]
    [InlineData("\"a ${\"b ${\"c\nx", 11, 1)]
    [InlineData("\"a ${\"b ${\"c", 11, 1)]
    [InlineData("\"a ${\"b ${c\nx", 11, 0)]
    [InlineData("\"${\"\"\"a", 3, 4)]
    [InlineData("\"${\"\"\"${a} b", 10, 2)]
    [InlineData("\"\"\"${\"a", 6, 1)]
    public void NestedStringsCutOffAtOnePlace_AreReportedOnce_AtTheInnermost(string text, int start, int length)
    {
        var (_, diagnostics) = TokenizeWithDiagnostics(text);

        AssertDiagnostic(Assert.Single(diagnostics), "Unterminated string literal", start, length);
    }

    [Fact]
    public void NestedStringsCutOffAtDifferentPlaces_AreEachReported()
    {
        // The line break ends the inner string but not the raw one, which runs to the end of the file.
        var (_, diagnostics) = TokenizeWithDiagnostics("\"\"\"${\"a\nb");

        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Unterminated string literal", start: 6, length: 1),
            d => AssertDiagnostic(d, "Unterminated string literal", start: 9, length: 0));
    }

    [Theory]
    [InlineData("'\\q", "Invalid escape sequence '\\q'", 2)]
    [InlineData("'\\uZZ", "Invalid Unicode escape sequence '\\u'; expected exactly four hexadecimal digits", 2)]
    public void MalformedEscape_InUnterminatedCharacter_ReportsBothAndResumesOnTheNextLine(
        string text, string escapeMessage, int escapeLength)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics(text + "\nx");

        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, escapeMessage, start: 1, length: escapeLength),
            d => AssertDiagnostic(d, "Invalid character literal", start: 0, length: text.Length));
        Assert.Equal(
            [TokenKind.CharacterLiteral, TokenKind.Identifier, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Equal("x", tokens[1].Value);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void BackslashAtEndOfLine_InCharacter_IsReportedAndLexingResumesOnTheNextLine(string newline)
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics($"'\\{newline}x");

        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Invalid escape sequence '\\'", start: 1, length: 1),
            d => AssertDiagnostic(d, "Invalid character literal", start: 0, length: 2));
        Assert.Equal(
            [TokenKind.CharacterLiteral, TokenKind.Identifier, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Equal("x", tokens[1].Value);
    }

    [Fact]
    public void BackslashAtEndOfFile_InCharacter_IsReported()
    {
        var (tokens, diagnostics) = TokenizeWithDiagnostics("'\\");

        Assert.Collection(
            diagnostics,
            d => AssertDiagnostic(d, "Invalid escape sequence '\\'", start: 1, length: 1),
            d => AssertDiagnostic(d, "Invalid character literal", start: 0, length: 2));
        Assert.Equal([TokenKind.CharacterLiteral, TokenKind.EndOfFile], tokens.Select(t => t.Kind));
    }

    private static void AssertDiagnostic(Diagnostic diagnostic, string message, int start, int length)
    {
        Assert.Equal(message, diagnostic.Message);
        Assert.Equal(new TextSpan(start, length), diagnostic.Span);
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
