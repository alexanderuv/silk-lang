using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// The user-facing description of syntax nodes, as diagnostics quote it.
/// </summary>
public sealed class SyntaxNodeDescriptionTests
{
    [Theory]
    [InlineData("a.b", "member access", "a member access")]
    [InlineData("if c { 1 } else { 2 }", "'if' expression", "an 'if' expression")]
    [InlineData("when { else -> 1 }", "'when' expression", "a 'when' expression")]
    [InlineData("-x", "unary expression", "a unary expression")]
    [InlineData("{ 1 }", "lambda expression", "a lambda expression")]
    [InlineData("x is Int", "'is' type test", "an 'is' type test")]
    [InlineData("x !is Int", "'!is' type test", "a '!is' type test")]
    [InlineData("x !in r", "'!in' test", "a '!in' test")]
    [InlineData("x as Int", "'as' cast", "an 'as' cast")]
    [InlineData("x as? Int", "'as?' cast", "an 'as?' cast")]
    [InlineData("a[0]", "index access", "an index access")]
    public void Expression_IsDescribedInWords(string source, string description, string withArticle)
    {
        var expression = ParseExpression(source, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(description, expression.Description);
        Assert.Equal(withArticle, expression.DescriptionWithArticle);
    }
}
