using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Regression tests for trailing-lambda parsing inside the parens of a condition
/// expression. The bug fixed by <see cref="Silk.Compiler.Syntax.ExpressionContext"/>
/// is that the parser previously suppressed trailing-lambda calls anywhere inside
/// a condition, including inside parenthesized subexpressions where the enclosing
/// '(' already disambiguates the construct's body.
/// </summary>
public sealed class ParserTrailingLambdaTests
{
    private static Expression ParseExpression(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var result = parser.ParseExpression();
        Assert.Empty(parser.Diagnostics);
        return result;
    }

    [Fact]
    public void Parse_If_WithTrailingLambdaInsideCallArgument()
    {
        // The inner `items.filter { x -> x + 1 }` is a trailing-lambda call passed
        // as the argument of foo(...). The outer `{ body }` is the if-body.
        // Suppression is lifted inside the parens of the condition's call —
        // before the fix, the inner trailing lambda was suppressed because the
        // parser checked condition state without consulting bracket depth.
        var expr = ParseExpression("if foo(items.filter { x -> x + 1 }) { body }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        var fooCall = Assert.IsType<CallExpression>(ifExpr.Condition);
        Assert.Null(fooCall.TrailingLambda); // foo's arg list is delimited by '(...)'.

        var arg = Assert.Single(fooCall.Arguments);
        var innerCall = Assert.IsType<CallExpression>(arg.Expression);
        Assert.NotNull(innerCall.TrailingLambda);
        Assert.NotNull(ifExpr.ThenBranch);
    }

    [Fact]
    public void Parse_While_WithTrailingLambdaInsideCallArgument()
    {
        var statement = ParseStatement("while foo(items.filter { x -> x + 1 }) { body }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        var fooCall = Assert.IsType<CallExpression>(whileStmt.Condition);
        Assert.Null(fooCall.TrailingLambda);

        var arg = Assert.Single(fooCall.Arguments);
        var innerCall = Assert.IsType<CallExpression>(arg.Expression);
        Assert.NotNull(innerCall.TrailingLambda);
    }

    [Fact]
    public void Parse_For_WithTrailingLambdaInsideCallArgument()
    {
        var statement = ParseStatement("for x in foo(items.filter { y -> y + 1 }) { body }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        var fooCall = Assert.IsType<CallExpression>(forStmt.Iterable);
        Assert.Null(fooCall.TrailingLambda);

        var arg = Assert.Single(fooCall.Arguments);
        var innerCall = Assert.IsType<CallExpression>(arg.Expression);
        Assert.NotNull(innerCall.TrailingLambda);
    }

    [Fact]
    public void Parse_When_WithTrailingLambdaInsideCallArgumentSubject()
    {
        var expr = ParseExpression("when foo(items.filter { y -> y + 1 }) { 1 -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.NotNull(whenExpr.Subject);
        var fooCall = Assert.IsType<CallExpression>(whenExpr.Subject);
        Assert.Null(fooCall.TrailingLambda);

        var arg = Assert.Single(fooCall.Arguments);
        var innerCall = Assert.IsType<CallExpression>(arg.Expression);
        Assert.NotNull(innerCall.TrailingLambda);
    }

    [Fact]
    public void Parse_If_TrailingLambdaSuppressedAtTopLevelOfCondition()
    {
        // Sanity check: at the TOP level of the condition (no enclosing brackets),
        // a '{' after a callable is the if-body, not a trailing lambda.
        var expr = ParseExpression("if items.filter(predicate) { body }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        var call = Assert.IsType<CallExpression>(ifExpr.Condition);
        Assert.Null(call.TrailingLambda);
        Assert.NotNull(ifExpr.ThenBranch);
    }
}
