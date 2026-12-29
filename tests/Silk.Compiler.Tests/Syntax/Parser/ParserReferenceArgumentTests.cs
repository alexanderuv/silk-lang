using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Arguments marked with <c>&amp;</c>, which pass a variable.
/// </summary>
public sealed class ParserReferenceArgumentTests
{
    private static Argument ParseOnlyArgument(string call)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(call)));
        var expression = Assert.IsType<CallExpression>(parser.ParseExpression());
        Assert.Empty(parser.Diagnostics);
        return Assert.Single(expression.Arguments);
    }

    [Theory]
    [InlineData("F(&x)", typeof(IdentifierExpression), "x")]
    [InlineData("F(&a[i])", typeof(IndexExpression), "a[i]")]
    [InlineData("F(&a[i++])", typeof(IndexExpression), "a[i++]")]
    [InlineData("F(&o.Field)", typeof(MemberAccessExpression), "o.Field")]
    [InlineData("F(&o.G()[0].X)", typeof(MemberAccessExpression), "o.G()[0].X")]
    [InlineData("F(&(x))", typeof(ParenthesizedExpression), "(x)")]
    [InlineData("F(\n    &x\n)", typeof(IdentifierExpression), "x")]
    public void MarkedArgument_HoldsTheAmpersandAndTheVariable(string call, Type operand, string text)
    {
        var argument = ParseOnlyArgument(call);

        Assert.Null(argument.Name);
        var ampersand = Assert.NotNull(argument.Ampersand);
        Assert.Equal((TokenKind.Ampersand, call.IndexOf('&')), (ampersand.Kind, ampersand.Span.Start));
        Assert.IsType(operand, argument.Expression);
        Assert.Equal(text, call[argument.Expression.Span.Start..argument.Expression.Span.End]);
        Assert.Equal($"&{text}", call[argument.Span.Start..argument.Span.End]);
    }

    [Fact]
    public void MarkedArgument_MayHaveAName()
    {
        const string call = "Uri(n: &x)";

        var argument = ParseOnlyArgument(call);

        Assert.Equal("n", argument.Name?.Value);
        Assert.Equal(call.IndexOf('&'), argument.Ampersand?.Span.Start);
        Assert.Equal("n: &x", call[argument.Span.Start..argument.Span.End]);
    }

    [Fact]
    public void ArgumentWithoutAMarker_HasNoAmpersand() => Assert.Null(ParseOnlyArgument("F(x)").Ampersand);

    [Fact]
    public void MarkedArguments_OwnTheirTokensAndPrintAsTheyAreWritten()
    {
        var source = SourceText.From("func Main() { F(a, &b, n: &c[0]) }");
        var unit = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source)).Parse();

        TokenOwnership.AssertEveryTokenHasOneOwner(source, unit);
        Assert.Contains("F(a, &b, n: &c[0])", Helpers.PrettyPrinter.Print(unit));
    }

    [Theory]
    [InlineData("let r = &x", 23, "Expected expression, got '&'")]
    [InlineData("return &x", 22, "Expected expression, got '&'")]
    [InlineData("&x", 15, "Expected expression, got '&'")]
    [InlineData("a[&i]", 17, "Expected expression, got '&'")]
    [InlineData("F(1 + &a)", 21, "Expected expression, got '&'")]
    [InlineData("F((&a))", 18, "Expected expression, got '&'")]
    [InlineData("F(&&a)", 18, "Expected expression, got '&'")]
    [InlineData("F(&a + 1)", 20, "Expected ')', got '+'")]
    [InlineData("F(&-a)", 18, "Expected expression, got '-'")]
    [InlineData("F(&!a)", 18, "Expected expression, got '!'")]
    [InlineData("F(&)", 18, "Expected expression, got ')'")]
    [InlineData("F(&n: a)", 19, "Expected ')', got ':'")]
    [InlineData("F(c ? &a : &b)", 21, "Expected an expression after '?' in a ternary, got '&'")]
    public void Marker_BelongsOnlyBeforeAVariableThatIsAWholeArgument(string statement, int column, string message)
    {
        var source = SourceText.From($"func Main() {{ {statement} }}");
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source));
        parser.Parse();

        var diagnostic = Assert.Single(parser.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal((column, message), (source.GetLineAndColumn(diagnostic.Span.Start).Column, diagnostic.Message));
    }
}
