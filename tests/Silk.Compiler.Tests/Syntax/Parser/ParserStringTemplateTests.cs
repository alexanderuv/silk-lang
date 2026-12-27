using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// String templates in regular and raw strings parse to the same AST shape.
/// </summary>
public sealed class ParserStringTemplateTests
{
    private static Expression ParseExpression(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var expression = parser.ParseExpression();
        Assert.Empty(parser.Diagnostics);
        return expression;
    }

    [Fact]
    public void RawStringTemplate_ParsesToInterpolatedString()
    {
        var expr = Assert.IsType<InterpolatedStringExpression>(ParseExpression("\"\"\"Hi $name, ${1 + 2}!\"\"\""));

        Assert.Collection(expr.Parts,
            p => Assert.Equal("Hi ", Assert.IsType<InterpolatedStringText>(p).Text),
            p => Assert.Equal("name", Assert.IsType<IdentifierExpression>(Assert.IsType<InterpolatedStringInterpolation>(p).Expression).Name),
            p => Assert.Equal(", ", Assert.IsType<InterpolatedStringText>(p).Text),
            p => Assert.IsType<BinaryExpression>(Assert.IsType<InterpolatedStringInterpolation>(p).Expression),
            p => Assert.Equal("!", Assert.IsType<InterpolatedStringText>(p).Text));
        Assert.Equal(new TextSpan(0, 25), expr.Span);
    }

    [Theory]
    [InlineData("\"$self.Name\"", 1, ".Name")]
    [InlineData("\"$self@Tag\"", 1, "@Tag")]
    [InlineData("\"\"\"$self{0}\"\"\"", 3, "{0}")]
    public void DollarSelf_IsSelfWithoutWhatFollows(string source, int start, string text)
    {
        var template = Assert.IsType<InterpolatedStringExpression>(ParseExpression(source));

        Assert.Collection(template.Parts,
            p =>
            {
                var self = Assert.IsType<SelfExpression>(Assert.IsType<InterpolatedStringInterpolation>(p).Expression);
                Assert.Null(self.Label);
                Assert.Equal(new TextSpan(start, 5), self.Span);
            },
            p => Assert.Equal(text, Assert.IsType<InterpolatedStringText>(p).Text));
    }

    [Fact]
    public void RawStringWithoutTemplate_ParsesToRawStringLiteral()
    {
        var literal = Assert.IsType<LiteralExpression>(ParseExpression("\"\"\"cost: $5\"\"\""));

        Assert.Equal(LiteralKind.RawString, literal.Kind);
        Assert.Equal("cost: $5", literal.Value);
    }

    [Fact]
    public void NestedTemplate_ParsesInnerStringAsInterpolatedString()
    {
        var outer = Assert.IsType<InterpolatedStringExpression>(ParseExpression("\"${\"inner $x\"}\""));

        var part = Assert.IsType<InterpolatedStringInterpolation>(Assert.Single(outer.Parts));
        var inner = Assert.IsType<InterpolatedStringExpression>(part.Expression);
        Assert.Equal(2, inner.Parts.Length);
    }
}
