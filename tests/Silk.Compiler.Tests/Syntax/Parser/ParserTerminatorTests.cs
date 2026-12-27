using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for Swift-style statement terminator: newline OR ';'.
/// Asymmetric continuation: an operator at the END of a line continues the
/// expression onto the next line; an operator at the START of a line does not.
/// Newlines inside '(' or '[' are suppressed. A line that starts with '.', '?.', '??' or
/// a lone '?' continues the expression. <see cref="ParserImplicitMemberTests"/> has the exception, in a <c>when</c>.
/// </summary>
public sealed class ParserTerminatorTests
{
    private static Block ParseSingleFunctionBody(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();
        var func = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var body = Assert.IsType<BlockFunctionBody>(func.Body);
        return body.Block;
    }

    private static Silk.Compiler.Syntax.Parser ParserFor(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        return new Silk.Compiler.Syntax.Parser(lexer);
    }

    [Fact]
    public void Newline_SeparatesStatements()
    {
        var block = ParseSingleFunctionBody("""
            func F() {
              let a = 1
              let b = 2
            }
            """);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void Semicolon_SeparatesStatements_OnSameLine()
    {
        var block = ParseSingleFunctionBody("func F() { let a = 1; let b = 2 }");
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void TwoStatements_SameLine_NoSeparator_ReportsError()
    {
        var parser = ParserFor("func F() { Print(1) Print(2) }");
        parser.Parse();
        Assert.Contains(parser.Diagnostics,
            d => d.Message.Contains("Consecutive statements", StringComparison.Ordinal));
    }

    [Fact]
    public void OpenParen_OnNewLine_DoesNotContinueAsCall()
    {
        // The motivating bug: `let a = "hi"` followed by `(Print(a))` on the
        // next line was being parsed as a call on the string literal. With the
        // Swift-style rule, '(' at the start of a line does NOT continue.
        var block = ParseSingleFunctionBody("""
            func F() {
              let a = "hi"
              (Print(a))
            }
            """);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void Minus_OnNewLine_DoesNotContinueAsBinary()
    {
        // `Print(a)` followed by `-1` on the next line should be two
        // statements (a call, then a unary `-1`), not `Print(a) - 1`.
        var block = ParseSingleFunctionBody("""
            func F() {
              Print(1)
              -1
            }
            """);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void TrailingBinaryOperator_ContinuesOntoNextLine()
    {
        // Asymmetric continuation: '+' at the END of a line means the
        // expression continues. The whole `1 + 2` should parse as one
        // statement (a single binary expression).
        var block = ParseSingleFunctionBody("""
            func F() {
              let x = 1 +
                2
            }
            """);
        Assert.Single(block.Statements);
    }

    [Fact]
    public void NewlinesInsideParens_AreSuppressed()
    {
        // Multi-line argument lists must work. The newline inside (...) does
        // not terminate the expression.
        var block = ParseSingleFunctionBody("""
            func F() {
              Print(
                1
              )
            }
            """);
        Assert.Single(block.Statements);
    }

    [Fact]
    public void NewlinesInsideBrackets_AreSuppressed()
    {
        // Same for indexing: a newline inside [...] should not terminate.
        var block = ParseSingleFunctionBody("""
            func F() {
              let x = arr[
                0
              ]
            }
            """);
        Assert.Single(block.Statements);
    }

    [Theory]
    [InlineData("a\n    .B")]
    [InlineData("a\n    ?.B")]
    [InlineData("a\n\n    .B")]
    [InlineData("a // comment\n    // comment\n    /* comment */ .B")]
    public void LineStartingWithADot_ContinuesTheExpression(string expression)
    {
        var block = ParseWithoutErrors($"let x = {expression}\n    G()");

        Assert.Equal(2, block.Statements.Length);
        var local = Assert.IsType<LocalDeclarationStatement>(block.Statements[0]);
        Assert.Equal("B", Assert.IsType<MemberAccessExpression>(local.Initializer).MemberName.Value);
    }

    [Fact]
    public void LinesStartingWithADot_ChainCalls()
    {
        var block = ParseWithoutErrors("a\n    .B(1)\n    ?.C()\n    .D = 2");

        var assignment = Assert.IsType<AssignmentStatement>(Assert.Single(block.Statements));
        var d = Assert.IsType<MemberAccessExpression>(assignment.Target);
        var c = Assert.IsType<MemberAccessExpression>(Assert.IsType<CallExpression>(d.Target).Callee);
        Assert.True(c.IsSafeNavigation);
        var b = Assert.IsType<MemberAccessExpression>(Assert.IsType<CallExpression>(c.Target).Callee);
        Assert.Equal("a", Assert.IsType<IdentifierExpression>(b.Target).Name);
    }

    [Fact]
    public void LineStartingWithADot_BindsToTheOperandBeforeIt()
    {
        var block = ParseWithoutErrors("a + b\n    .C");

        var sum = Assert.IsType<BinaryExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(block.Statements)).Expression);
        Assert.IsType<MemberAccessExpression>(sum.Right);
    }

    [Fact]
    public void LineStartingWithADot_ContinuesAConditionBeforeItsBody()
    {
        var block = ParseWithoutErrors("if a\n    .B { C() }");

        var conditional = Assert.IsType<IfExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(block.Statements)).Expression);
        Assert.IsType<MemberAccessExpression>(conditional.Condition);
    }

    [Theory]
    [InlineData("if c { a } else { b }", typeof(IfExpression))]
    [InlineData("try { a } catch { b }", typeof(TryExpression))]
    [InlineData("when { c -> a; else -> b }", typeof(WhenExpression))]
    public void LineStartingWithADot_AppliesToTheWholeControlFlowExpression(string expression, Type target)
    {
        var block = ParseWithoutErrors($"{expression}\n    .B");

        var member = Assert.IsType<MemberAccessExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(block.Statements)).Expression);
        Assert.IsType(target, member.Target);
    }

    [Theory]
    [InlineData("a\n    ?? b")]
    [InlineData("a\n\n    ??b")]
    [InlineData("a // comment\n    /* comment */ ?? b")]
    [InlineData("a ??\n    b")]
    public void LineStartingOrEndingWithNullCoalescing_ContinuesTheExpression(string expression)
    {
        var block = ParseWithoutErrors($"let x = {expression}\n    G()");

        Assert.Equal(2, block.Statements.Length);
        var local = Assert.IsType<LocalDeclarationStatement>(block.Statements[0]);
        var coalescing = Assert.IsType<BinaryExpression>(local.Initializer);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
        Assert.Equal("b", Assert.IsType<IdentifierExpression>(coalescing.Right).Name);
    }

    [Theory]
    [InlineData("a!!\n    .B", "a!!.B")]
    [InlineData("a!!\n    ?.B", "a!!?.B")]
    [InlineData("a!!\n    ?? b", "a!! ?? b")]
    [InlineData("a\n    ?.B!!\n    // comment\n    .C\n    ?? b\n    ?? c", "a?.B!!.C ?? b ?? c")]
    [InlineData("a\n    ?.B?[0]\n    ?.C()", "a?.B?[0]?.C()")]
    [InlineData("if c {\n    a\n    // comment\n    ?.B()\n    d!!\n    .E()\n}", "if c { a?.B(); d!!.E() }")]
    [InlineData("when x {\n    1 -> a\n        ?.B()\n    2 -> a!!\n        .B()\n    else -> a\n        // comment\n        ?? b\n}", "when x { 1 -> a?.B(); 2 -> a!!.B(); else -> a ?? b }")]
    public void LinesStartingWithANullOperator_MeanTheSameAsOnOneLine(string lines, string line)
        => Assert.Equal(Helpers.PrettyPrinter.Print(ParseWithoutErrors(line)), Helpers.PrettyPrinter.Print(ParseWithoutErrors(lines)));

    [Fact]
    public void LineStartingWithNullCoalescing_AfterACast_AppliesToTheCast()
    {
        var block = ParseWithoutErrors("let x = a as Int\n    ?? 0\n    G()");

        Assert.Equal(2, block.Statements.Length);
        var coalescing = Assert.IsType<BinaryExpression>(Assert.IsType<LocalDeclarationStatement>(block.Statements[0]).Initializer);
        Assert.IsType<AsExpression>(coalescing.Left);
    }

    [Theory]
    [InlineData("...")]
    [InlineData("..<")]
    public void LineStartingWithARangeOperator_DoesNotContinueTheExpression(string op)
    {
        var parser = ParserFor($"func F() {{\n    let x = 1\n    {op}5\n}}");

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(parser.Parse().Declarations));

        Assert.Equal("Unexpected '.'", Assert.Single(parser.Diagnostics).Message);
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        Assert.Equal(2, block.Statements.Length);
        Assert.IsType<LiteralExpression>(Assert.IsType<LocalDeclarationStatement>(block.Statements[0]).Initializer);
    }

    [Theory]
    [InlineData("=", "=")]
    [InlineData("+=", "=")]
    [InlineData("-=", "=")]
    [InlineData("*=", "*")]
    [InlineData("/=", "/")]
    [InlineData("%=", "%")]
    public void LineStartingWithAnAssignmentOperator_DoesNotContinueTheStatement(string op, string unexpected)
    {
        // '+' and '-' start a unary operand, so the error is at the '=' after them.
        var parser = ParserFor($"func F() {{\n    x.Y\n    {op} 2\n    G()\n}}");

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(parser.Parse().Declarations));

        Assert.Equal($"Unexpected '{unexpected}'", Assert.Single(parser.Diagnostics).Message);
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        Assert.Equal(3, block.Statements.Length);
        Assert.IsType<MemberAccessExpression>(Assert.IsType<ExpressionStatement>(block.Statements[0]).Expression);
        Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[2]).Expression);
    }

    [Theory]
    [InlineData("=")]
    [InlineData("+=")]
    public void LineEndingWithAnAssignmentOperator_ContinuesOntoTheNextLine(string op)
    {
        var block = ParseWithoutErrors($"x {op}\n    2");

        Assert.IsType<AssignmentStatement>(Assert.Single(block.Statements));
    }

    /// <summary>
    /// Parses a function with <paramref name="statements"/> as its body, without any error.
    /// </summary>
    private static Block ParseWithoutErrors(string statements)
    {
        var parser = ParserFor($"func F() {{\n    {statements}\n}}");
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(parser.Parse().Declarations));
        Assert.Empty(parser.Diagnostics);
        return Assert.IsType<BlockFunctionBody>(function.Body).Block;
    }
}
