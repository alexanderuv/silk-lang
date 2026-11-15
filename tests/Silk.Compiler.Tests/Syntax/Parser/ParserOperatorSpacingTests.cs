using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// A multi-token operator forms only from tokens written against each other:
/// whitespace or a comment between them splits it into separate operators.
/// </summary>
public sealed class ParserOperatorSpacingTests
{
    /// <summary>Length of the <c>func F() {</c> line <see cref="ParseBlock"/> wraps the body in.</summary>
    private const int BodyOffset = 11;

    private static Expression Parse(string source, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var expression = parser.ParseExpression();
        diagnostics = [.. parser.Diagnostics];
        return expression;
    }

    [Theory]
    [InlineData("a - -b", "Subtract", "Minus")]
    [InlineData("a + +b", "Add", "Plus")]
    [InlineData("a - /* c */-b", "Subtract", "Minus")]
    public void SpacedRepeatedSign_ParsesAsBinaryOverUnary(string source, string binary, string unary)
    {
        var expression = Parse(source, out var diagnostics);

        Assert.Empty(diagnostics);
        var binaryExpression = Assert.IsType<BinaryExpression>(expression);
        Assert.Equal(binary, binaryExpression.Operator.Kind.ToString());
        Assert.IsType<IdentifierExpression>(binaryExpression.Left);
        var unaryExpression = Assert.IsType<UnaryExpression>(binaryExpression.Right);
        Assert.Equal(unary, unaryExpression.Kind.ToString());
        Assert.True(unaryExpression.IsPrefix);
        Assert.IsType<IdentifierExpression>(unaryExpression.Operand);
    }

    [Fact]
    public void SpacedEqualsAfterEquality_IsSyntaxError()
    {
        const string line = "let b = a == = 2";
        ParseBlock(line, out var diagnostics);

        // '==' takes the detached '=' as the start of its right operand.
        var diagnostic = diagnostics[0];
        Assert.Equal("SILK1002", diagnostic.Descriptor.Id);
        Assert.Equal("Unexpected token 'Equals'", diagnostic.Message);
        Assert.Equal(line.LastIndexOf('='), diagnostic.Span.Start - BodyOffset);
    }

    [Fact]
    public void SpacedBangEquals_IsSyntaxError()
    {
        const string line = "let c = a ! = 2";
        ParseBlock(line, out var diagnostics);

        // The initializer ends at 'a': a detached '!' is no infix operator.
        var diagnostic = diagnostics[0];
        Assert.Equal("SILK1006", diagnostic.Descriptor.Id);
        Assert.Equal("Consecutive statements on a line must be separated by ';' or a newline", diagnostic.Message);
        Assert.Equal(line.IndexOf('!'), diagnostic.Span.Start - BodyOffset);
    }

    [Theory]
    [InlineData("a == b", "Equals")]
    [InlineData("a === b", "ReferenceEquals")]
    [InlineData("a != b", "NotEquals")]
    [InlineData("a >= b", "GreaterThanOrEqual")]
    [InlineData("a ?: b", "Elvis")]
    public void AttachedTokens_FormOneOperator(string source, string kind)
    {
        var expression = Parse(source, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(kind, Assert.IsType<BinaryExpression>(expression).Operator.Kind.ToString());
    }

    [Fact]
    public void SpacedPlusEquals_IsNotCompoundAssignment()
    {
        ParseBlock("x + = 1", out var diagnostics);

        Assert.NotEmpty(diagnostics);
    }

    [Fact]
    public void AttachedPostfixDecrement_StillParses()
    {
        var statement = Assert.IsType<ExpressionStatement>(ParseStatement("a--"));
        var unary = Assert.IsType<UnaryExpression>(statement.Expression);
        Assert.Equal(UnaryOperatorKind.PostfixDecrement, unary.Kind);
    }
}
