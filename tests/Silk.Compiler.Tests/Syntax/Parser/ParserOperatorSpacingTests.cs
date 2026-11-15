using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// A multi-token operator forms only from tokens written against each other:
/// whitespace or a comment between them splits it into separate operators.
/// </summary>
public sealed class ParserOperatorSpacingTests
{
    [Theory]
    [InlineData("a - -b", BinaryOperatorKind.Subtract, UnaryOperatorKind.Minus)]
    [InlineData("a + +b", BinaryOperatorKind.Add, UnaryOperatorKind.Plus)]
    [InlineData("a - /* c */-b", BinaryOperatorKind.Subtract, UnaryOperatorKind.Minus)]
    public void SpacedRepeatedSign_ParsesAsBinaryOverUnary(string source, Enum binary, Enum unary)
    {
        var expression = ParseExpression(source, out var diagnostics);

        Assert.Empty(diagnostics);
        var binaryExpression = Assert.IsType<BinaryExpression>(expression);
        Assert.Equal(binary, binaryExpression.Operator.Kind);
        Assert.IsType<IdentifierExpression>(binaryExpression.Left);
        var unaryExpression = Assert.IsType<UnaryExpression>(binaryExpression.Right);
        Assert.Equal(unary, unaryExpression.Kind);
        Assert.True(unaryExpression.IsPrefix);
        Assert.IsType<IdentifierExpression>(unaryExpression.Operand);
    }

    [Theory]
    [InlineData("- -b", UnaryOperatorKind.Minus)]
    [InlineData("+ +b", UnaryOperatorKind.Plus)]
    public void SpacedRepeatedPrefixSign_ParsesAsNestedUnary(string source, Enum unary)
    {
        var expression = ParseExpression(source, out var diagnostics);

        Assert.Empty(diagnostics);
        var outer = Assert.IsType<UnaryExpression>(expression);
        Assert.Equal(unary, outer.Kind);
        var inner = Assert.IsType<UnaryExpression>(outer.Operand);
        Assert.Equal(unary, inner.Kind);
        Assert.IsType<IdentifierExpression>(inner.Operand);
    }

    [Fact]
    public void SpacedEqualsAfterEquality_IsSyntaxError()
    {
        // '==' takes the detached '=' as the start of its right operand.
        AssertSpacedOperatorError("let b = a == = 2", "SILK1002", "Unexpected token 'Equals'", "= 2", diagnosticCount: 2);
    }

    [Fact]
    public void SpacedBangEquals_IsSyntaxError()
    {
        // The initializer ends at 'a': a detached '!' is no infix operator.
        AssertSpacedOperatorError("let c = a ! = 2", "SILK1006",
            "Consecutive statements on a line must be separated by ';' or a newline", "! = 2", diagnosticCount: 3);
    }

    /// <summary>
    /// Every other multi-token operator splits the same way when its tokens are spaced.
    /// <paramref name="at"/> is the text at which the first diagnostic starts.
    /// </summary>
    [Theory]
    [InlineData("x + = 1", "SILK1002", "Unexpected token 'Equals'", "= 1", 2)]
    [InlineData("let a = x - > y", "SILK1002", "Unexpected token 'GreaterThan'", "> y", 2)]
    [InlineData("let a = x < = y", "SILK1002", "Unexpected token 'Equals'", "= y", 2)]
    [InlineData("let a = x . . . y", "SILK1007", "Expected member name", " . . y", 2)]
    [InlineData("let a = x . . < y", "SILK1007", "Expected member name", " . < y", 2)]
    [InlineData("let a = x .. . y", "SILK1007", "Expected member name", ". . y", 2)]
    [InlineData("let a = x .. < y", "SILK1007", "Expected member name", ". < y", 2)]
    [InlineData("let a = x & & y", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "& & y", 3)]
    [InlineData("let a = x | | y", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "| | y", 3)]
    [InlineData("x - = 1", "SILK1002", "Unexpected token 'Equals'", "= 1", 2)]
    [InlineData("x * = 1", "SILK1002", "Unexpected token 'Equals'", "= 1", 2)]
    [InlineData("x / = 1", "SILK1002", "Unexpected token 'Equals'", "= 1", 2)]
    [InlineData("x % = 1", "SILK1002", "Unexpected token 'Equals'", "= 1", 2)]
    [InlineData("let a = x > = y", "SILK1002", "Unexpected token 'Equals'", "= y", 2)]
    [InlineData("let a = x ! !", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "! !", 2)]
    [InlineData("let a = when (x) { 1 - > 2 else -> 3 }", "SILK1002", "Unexpected token 'GreaterThan'", "> 2", 3)]
    [InlineData("let f = { x - > x }", "SILK1002", "Unexpected token 'GreaterThan'", "> x", 2)]
    [InlineData("func G(f: (Int) - > Int) { }", "SILK1001", "Expected CloseParen, got Minus", " - > Int", 5)]
    [InlineData("x = = 1", "SILK1002", "Unexpected token 'Equals'", "= 1", 2)]
    [InlineData("let a = x = = y", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "= = y", 1)]
    [InlineData("let a = x ! = = y", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "! = = y", 2)]
    [InlineData("let a = x ! is Int", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "! is Int", 3)]
    [InlineData("let a = x ! in y", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "! in y", 3)]
    [InlineData("let a = when (x) { ! is Int -> 1 else -> 2 }", "SILK1002", "Unexpected token 'IsKeyword'", "is Int", 6)]
    [InlineData("let a = when (x) { ! in y -> 1 else -> 2 }", "SILK1002", "Unexpected token 'InKeyword'", "in y", 6)]
    public void SpacedOperatorTokens_AreSyntaxError(string line, string id, string message, string at, int diagnosticCount)
    {
        AssertSpacedOperatorError(line, id, message, at, diagnosticCount);
    }

    [Theory]
    [InlineData("a == b", BinaryOperatorKind.Equals)]
    [InlineData("a === b", BinaryOperatorKind.ReferenceEquals)]
    [InlineData("a != b", BinaryOperatorKind.NotEquals)]
    [InlineData("a >= b", BinaryOperatorKind.GreaterThanOrEqual)]
    [InlineData("a <= b", BinaryOperatorKind.LessThanOrEqual)]
    [InlineData("a && b", BinaryOperatorKind.And)]
    [InlineData("a || b", BinaryOperatorKind.Or)]
    [InlineData("a !== b", BinaryOperatorKind.ReferenceNotEquals)]
    public void AttachedTokens_FormOneOperator(string source, Enum kind)
    {
        var expression = ParseExpression(source, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(kind, Assert.IsType<BinaryExpression>(expression).Operator.Kind);
    }

    [Fact]
    public void AttachedPostfixDecrement_StillParses()
    {
        var statement = Assert.IsType<ExpressionStatement>(ParseStatement("a--"));
        var unary = Assert.IsType<UnaryExpression>(statement.Expression);
        Assert.Equal(UnaryOperatorKind.PostfixDecrement, unary.Kind);
    }

    private static void AssertSpacedOperatorError(string line, string id, string message, string at, int diagnosticCount)
    {
        ParseBlock(line, out var diagnostics);

        Assert.Equal(diagnosticCount, diagnostics.Count);
        var diagnostic = diagnostics[0];
        Assert.Equal(id, diagnostic.Descriptor.Id);
        Assert.Equal(message, diagnostic.Message);
        Assert.Equal(line.LastIndexOf(at, StringComparison.Ordinal), diagnostic.Span.Start - BodyStart);
    }
}
