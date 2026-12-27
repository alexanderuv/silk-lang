using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

/// <summary>
/// Names written in backticks, which may be keywords, and the errors for malformed ones.
/// </summary>
public sealed class LexerEscapedIdentifierTests
{
    private const string MissingBacktick = "SILK0009: Escaped identifier is missing its closing '`'";
    private const string MissingName = "SILK0010: Escaped identifier must contain a name";

    private static (List<Token> Tokens, DiagnosticBag Diagnostics) Tokenize(string text)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(text));
        return (lexer.Tokenize().ToList(), lexer.Diagnostics);
    }

    /// <summary>Every hard and soft keyword.</summary>
    public static TheoryData<string> Keywords =>
    [
        .. Enum.GetValues<TokenKind>()
            .Where(kind => kind.ToString().EndsWith("Keyword", StringComparison.Ordinal))
            .Select(kind => TokenSpelling.Of(kind).Trim('\'')),
    ];

    [Theory]
    [MemberData(nameof(Keywords))]
    [InlineData("count")]
    [InlineData("_private1")]
    [InlineData("_")]
    [InlineData("日本語")]
    public void NameInBackticks_IsOneIdentifier(string name)
    {
        var (tokens, diagnostics) = Tokenize($"x `{name}` y");

        Assert.Empty(diagnostics);
        Assert.Equal([TokenKind.Identifier, TokenKind.Identifier, TokenKind.Identifier, TokenKind.EndOfFile], tokens.Select(t => t.Kind));
        Assert.Equal(name, tokens[1].Value);
        Assert.Equal(new TextSpan(2, name.Length + 2), tokens[1].Span);
        Assert.Equal("y", tokens[2].Value);
    }

    [Theory]
    [InlineData("\"${`class`}\"")]
    [InlineData("\"\"\"${`class`}\"\"\"")]
    public void NameInBackticks_InAnInterpolation_IsAnIdentifier(string text)
    {
        var (tokens, diagnostics) = Tokenize(text);

        Assert.Empty(diagnostics);
        Assert.Equal(
            [TokenKind.StringStart, TokenKind.InterpolationStart, TokenKind.Identifier, TokenKind.InterpolationEnd,
             TokenKind.StringEnd, TokenKind.EndOfFile],
            tokens.Select(t => t.Kind));
        Assert.Equal("class", tokens[2].Value);
    }

    [Theory]
    [InlineData("\"$`class`\"")]
    [InlineData("\"\"\"$`class`\"\"\"")]
    public void DollarBeforeABacktick_IsText(string text)
    {
        var (tokens, diagnostics) = Tokenize(text);

        Assert.Empty(diagnostics);
        Assert.DoesNotContain(tokens, t => t.Kind is TokenKind.InterpolatedIdentifier or TokenKind.Identifier);
        Assert.Contains(tokens, t => t.Value is "$`class`");
    }

    [Theory]
    [InlineData("\"$class $null $super\"", "$class $null $super")]
    [InlineData("\"\"\"$class $null $super\"\"\"", "$class $null $super")]
    [InlineData("\"\\$self\"", "$self")]
    public void DollarBeforeAHardKeywordOrAfterABackslash_IsText(string text, string content)
    {
        var (tokens, diagnostics) = Tokenize(text);

        Assert.Empty(diagnostics);
        Assert.DoesNotContain(tokens, t => t.Kind == TokenKind.InterpolatedIdentifier);
        Assert.Contains(tokens, t => t.Value is string value && value == content);
    }

    [Theory]
    [InlineData("\"$it\"", "it")]
    [InlineData("\"$classes\"", "classes")]
    [InlineData("\"\"\"$class $it\"\"\"", "it")]
    [InlineData("\"$selfish\"", "selfish")]
    [InlineData("\"$self\"", "self")]
    [InlineData("\"\"\"$self\"\"\"", "self")]
    [InlineData("\"\"\"\\$self\"\"\"", "self")]
    public void DollarBeforeAnyOtherNameOrSelf_IsAnInterpolation(string text, string name)
    {
        var (tokens, diagnostics) = Tokenize(text);

        Assert.Empty(diagnostics);
        Assert.Equal(name, Assert.Single(tokens, t => t.Kind == TokenKind.InterpolatedIdentifier).Value);
    }

    /// <summary>
    /// A name with no closing backtick ends after its letters, digits and underscores, and
    /// the rest of its line is read as usual. A later backtick does not close it when it is
    /// in a literal or a comment, after the interpolation, or opens a name of its own.
    /// </summary>
    [Theory]
    [InlineData("`class", "`class", "class", "")]
    [InlineData("`class = 1", "`class", "class", "= 1")]
    [InlineData("`1st = 1", "`1st", "`1st", "= 1")]
    [InlineData("`", "`", "`", "")]
    [InlineData("` = 1", "`", "`", "= 1")]
    [InlineData("`class = `object`", "`class", "class", "= `object`")]
    [InlineData("`class, `object`, `is`", "`class", "class", ", `object`, `is`")]
    [InlineData("`class + \"`\"", "`class", "class", "+ \"`\"")]
    [InlineData("`class + \"\\\"`\"", "`class", "class", "+ \"\\\"`\"")]
    [InlineData("`class + '`'", "`class", "class", "+ '`'")]
    [InlineData("`class // see `object`", "`class", "class", "")]
    [InlineData("`class = 1 // the `+` operator", "`class", "class", "= 1")]
    [InlineData("`class = 1 // ` is required here", "`class", "class", "= 1")]
    [InlineData("`class /* ` */ = 1", "`class", "class", "= 1")]
    public void MissingClosingBacktick_IsReportedOnce(string text, string name, string value, string rest)
    {
        foreach (var lineEnd in (string[])["", "\n", "\r\n"])
        {
            var (tokens, diagnostics) = Tokenize($"{text}{lineEnd}");

            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal(MissingBacktick, diagnostic.ToString());
            Assert.Equal(new TextSpan(0, name.Length), diagnostic.Span);
            Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
            Assert.Equal(value, tokens[0].Value);
            Assert.Equal(diagnostic.Span, tokens[0].Span);
            Assert.Equal(Tokenize(rest).Tokens.Select(t => (t.Kind, t.Value)), tokens[1..].Select(t => (t.Kind, t.Value)));
        }
    }

    [Fact]
    public void MissingClosingBacktick_DoesNotReachTheNextLine()
    {
        var (tokens, diagnostics) = Tokenize("`class\nx `");

        Assert.Equal([new TextSpan(0, 6), new TextSpan(9, 1)], diagnostics.Select(d => d.Span));
        Assert.All(diagnostics, d => Assert.Equal(MissingBacktick, d.ToString()));
        Assert.Equal(["class", "x", "`", null], tokens.Select(t => t.Value));
    }

    [Theory]
    [InlineData("\"${`class}\"")]
    [InlineData("\"${`class} `\"")]
    [InlineData("\"\"\"${`class} `\"\"\"")]
    public void MissingClosingBacktick_InAnInterpolation_LeavesTheRestOfTheString(string text)
    {
        var (tokens, diagnostics) = Tokenize(text);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(MissingBacktick, diagnostic.ToString());
        Assert.Equal("`class", text[diagnostic.Span.Start..diagnostic.Span.End]);
        Assert.Equal([TokenKind.Identifier, TokenKind.InterpolationEnd], tokens.SkipWhile(t => t.Kind != TokenKind.Identifier).Take(2).Select(t => t.Kind));
        Assert.Contains(tokens, t => t.Kind == TokenKind.StringEnd);
    }

    [Theory]
    [InlineData("``")]
    [InlineData("` `")]
    [InlineData("`1st`")]
    [InlineData("`my var`")]
    [InlineData("` class`")]
    [InlineData("`class `")]
    [InlineData("`my-var`")]
    [InlineData("`System.Text`")]
    [InlineData("`it's`")]
    [InlineData("`a\"b`")]
    [InlineData("`says \"hi\" twice`")]
    [InlineData("`http://x`")]
    public void TextThatIsNotAName_IsReportedOnce(string escaped)
    {
        var (tokens, diagnostics) = Tokenize($"{escaped} = `x`");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(MissingName, diagnostic.ToString());
        Assert.Equal(new TextSpan(0, escaped.Length), diagnostic.Span);
        Assert.Equal([TokenKind.Identifier, TokenKind.Equals, TokenKind.Identifier, TokenKind.EndOfFile], tokens.Select(t => t.Kind));
        Assert.Equal(diagnostic.Span, tokens[0].Span);

        // Its value is its text as written, which no name can equal.
        Assert.Equal(escaped, tokens[0].Value);
    }
}
