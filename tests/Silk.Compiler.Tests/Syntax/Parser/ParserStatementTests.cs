using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for statement parsing including loops.
/// Tasks: T154-T156
/// </summary>
public sealed class ParserStatementTests
{
    #region T154: For Loop Tests

    [Fact]
    public void Parse_ForInLoop()
    {
        var statement = ParseStatement("for i in items { }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.Equal("i", forStmt.Variable.Value?.ToString());
        Assert.NotNull(forStmt.Iterable);
        Assert.NotNull(forStmt.Body);
    }

    [Fact]
    public void Parse_ForInRange()
    {
        var statement = ParseStatement("for i in 1...10 { }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(forStmt.Iterable);
        Assert.IsType<RangeExpression>(forStmt.Iterable);
    }

    [Fact]
    public void Parse_ForInExclusiveRange()
    {
        var statement = ParseStatement("for i in 0..<count { }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(forStmt.Iterable);
        var range = Assert.IsType<RangeExpression>(forStmt.Iterable);
        Assert.True(range.IsExclusive);
    }

    [Fact]
    public void Parse_ForWithBodyStatements()
    {
        var statement = ParseStatement("for i in items { sum = sum + i }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(forStmt.Body);
    }

    [Fact]
    public void Parse_LabeledFor()
    {
        var statement = ParseStatement("outer@ for i in items { }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(forStmt.Label);
        Assert.Equal("outer", forStmt.Label?.Value?.ToString());
    }

    [Fact]
    public void Parse_NestedForLoops()
    {
        var statement = ParseStatement("for i in a { for j in b { } }");

        var outer = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(outer.Body);
    }

    [Fact]
    public void Parse_ForWithTypedVariable()
    {
        var statement = ParseStatement("for item: String in items { }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.Equal("item", forStmt.Variable.Value?.ToString());
        Assert.NotNull(forStmt.VariableType);
        Assert.Equal("String", ((Silk.Compiler.Syntax.Nodes.Types.SimpleTypeSyntax)forStmt.VariableType).Name.Value?.ToString());
        Assert.NotNull(forStmt.Iterable);
    }

    [Fact]
    public void Parse_ForWithGenericTypedVariable()
    {
        var statement = ParseStatement("for item: List<String> in items { }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(forStmt.VariableType);
    }

    [Fact]
    public void Parse_ForLet_IsParsedSoTheBinderCanReportIt()
    {
        var forStmt = Assert.IsType<ForStatement>(ParseStatement("for let i in 1...3 { }"));
        Assert.Equal(Silk.Compiler.Lexer.TokenKind.LetKeyword, Assert.NotNull(forStmt.BindingKeyword).Kind);
        Assert.Equal("i", forStmt.Variable.Value?.ToString());
        Assert.Null(forStmt.Destructuring);
    }

    [Fact]
    public void Parse_ForVar_IsParsedSoTheBinderCanReportIt()
    {
        var forStmt = Assert.IsType<ForStatement>(ParseStatement("for var i in 1...3 { }"));
        Assert.Equal(Silk.Compiler.Lexer.TokenKind.VarKeyword, Assert.NotNull(forStmt.BindingKeyword).Kind);
    }

    [Fact]
    public void Parse_ForWithoutKeyword_HasNoBindingKeyword()
    {
        var forStmt = Assert.IsType<ForStatement>(ParseStatement("for i in 1...3 { }"));
        Assert.Null(forStmt.BindingKeyword);
    }

    [Fact]
    public void Parse_ForWithTypeAnnotation()
    {
        var forStmt = Assert.IsType<ForStatement>(ParseStatement("for i: Long in 1...3 { }"));
        Assert.NotNull(forStmt.VariableType);
        Assert.Equal("i", forStmt.Variable.Value?.ToString());
    }

    [Fact]
    public void Parse_ForWithDestructuring()
    {
        var forStmt = Assert.IsType<ForStatement>(ParseStatement("for (key, value) in pairs { }"));
        var pattern = Assert.IsType<DestructuringPattern>(forStmt.Destructuring);
        Assert.Equal(["key", "value"], pattern.Names.Select(n => n.Value?.ToString()));
        Assert.Null(forStmt.VariableType);
    }

    [Fact]
    public void Parse_ForWithSingleNameDestructuring()
    {
        var forStmt = Assert.IsType<ForStatement>(ParseStatement("for (x) in items { }"));
        Assert.NotNull(forStmt.Destructuring);
        Assert.Single(forStmt.Destructuring.Names);
    }

    #endregion

    #region T155: While Loop Tests

    [Fact]
    public void Parse_WhileLoop()
    {
        var statement = ParseStatement("while condition { }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        Assert.NotNull(whileStmt.Condition);
        Assert.NotNull(whileStmt.Body);
        Assert.Null(whileStmt.Label);
    }

    [Fact]
    public void Parse_WhileWithComparisonCondition()
    {
        var statement = ParseStatement("while i < 10 { }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        var condition = Assert.IsType<BinaryExpression>(whileStmt.Condition);
        Assert.Equal(BinaryOperatorKind.LessThan, condition.Operator.Kind);
    }

    [Fact]
    public void Parse_WhileWithLogicalCondition()
    {
        var statement = ParseStatement("while a && b { }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        var condition = Assert.IsType<BinaryExpression>(whileStmt.Condition);
        Assert.Equal(BinaryOperatorKind.And, condition.Operator.Kind);
    }

    [Fact]
    public void Parse_WhileTrue()
    {
        var statement = ParseStatement("while true { }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        var condition = Assert.IsType<LiteralExpression>(whileStmt.Condition);
        Assert.Equal(LiteralKind.True, condition.Kind);
    }

    [Fact]
    public void Parse_LabeledWhile()
    {
        var statement = ParseStatement("loop@ while condition { }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        Assert.NotNull(whileStmt.Label);
        Assert.Equal("loop", whileStmt.Label?.Value?.ToString());
    }

    [Fact]
    public void Parse_WhileWithBody()
    {
        var statement = ParseStatement("while condition { x = x + 1 }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        Assert.NotNull(whileStmt.Body);
    }

    #endregion

    #region T156: Do-While Loop Tests

    [Fact]
    public void Parse_DoWhileLoop()
    {
        var statement = ParseStatement("do { } while condition");

        var doWhile = Assert.IsType<DoWhileStatement>(statement);
        Assert.NotNull(doWhile.Body);
        Assert.NotNull(doWhile.Condition);
        Assert.Null(doWhile.Label);
    }

    [Fact]
    public void Parse_DoWhileWithBody()
    {
        var statement = ParseStatement("do { x = x + 1 } while x < 10");

        var doWhile = Assert.IsType<DoWhileStatement>(statement);
        Assert.NotNull(doWhile.Body);
        var condition = Assert.IsType<BinaryExpression>(doWhile.Condition);
        Assert.Equal(BinaryOperatorKind.LessThan, condition.Operator.Kind);
    }

    [Fact]
    public void Parse_DoWhileWithLogicalCondition()
    {
        var statement = ParseStatement("do { } while a || b");

        var doWhile = Assert.IsType<DoWhileStatement>(statement);
        var condition = Assert.IsType<BinaryExpression>(doWhile.Condition);
        Assert.Equal(BinaryOperatorKind.Or, condition.Operator.Kind);
    }

    [Fact]
    public void Parse_LabeledDoWhile()
    {
        var statement = ParseStatement("loop@ do { } while condition");

        var doWhile = Assert.IsType<DoWhileStatement>(statement);
        Assert.NotNull(doWhile.Label);
        Assert.Equal("loop", doWhile.Label?.Value?.ToString());
    }

    [Fact]
    public void Parse_NestedDoWhile()
    {
        var statement = ParseStatement("do { do { } while inner } while outer");

        var outer = Assert.IsType<DoWhileStatement>(statement);
        Assert.NotNull(outer.Body);
    }

    #endregion

    #region Statement node kinds

    [Theory]
    [InlineData("while c { }", typeof(WhileStatement))]
    [InlineData("do { } while c", typeof(DoWhileStatement))]
    [InlineData("for i in items { }", typeof(ForStatement))]
    [InlineData("outer@ while c { }", typeof(WhileStatement))]
    [InlineData("outer@ do { } while c", typeof(DoWhileStatement))]
    [InlineData("outer@ for i in items { }", typeof(ForStatement))]
    public void Parse_Loop_IsAStatementOfItsOwnKind(string source, Type expected)
    {
        var statement = ParseStatement(source);

        Assert.IsType(expected, statement);
    }

    [Theory]
    [InlineData("outer@ while c { }")]
    [InlineData("outer@ do { } while c")]
    [InlineData("outer@ for i in items { }")]
    public void Parse_LabeledLoop_SpanStartsAtTheLabel(string source)
    {
        var block = ParseBlock(source, out var diagnostics);

        Assert.Empty(diagnostics);
        var statement = Assert.Single(block.Statements);
        // The statement starts on the line after the function's opening brace.
        Assert.Equal(block.OpenBrace?.Span.End + 1, statement.Span.Start);
    }

    // A loop body is a block (grammar/silk.ebnf): unlike a when entry's controlBody,
    // a single statement without braces is not a loop body. The loop is still parsed with it.
    [Theory]
    [InlineData("while c F()", "'F'", 8)]
    [InlineData("while c x = 1", "'x'", 8)]
    [InlineData("for i in items F(i)", "'F'", 15)]
    [InlineData("do F() while c", "'F'", 3)]
    [InlineData("outer@ while c F()", "'F'", 15)]
    [InlineData("outer@ for i in items F(i)", "'F'", 22)]
    [InlineData("outer@ do F() while c", "'F'", 10)]
    public void Parse_LoopBodyWithoutBraces_IsReportedOnce(string source, string found, int column)
    {
        var block = ParseBlock(source, out var diagnostics);

        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedToken, only.Descriptor);
        Assert.Equal($"Expected '{{', got {found}", only.Message);
        Assert.Equal(block.OpenBrace?.Span.End + 1 + column, only.Span.Start);
        var body = Assert.Single(block.Statements) switch
        {
            WhileStatement loop => loop.Body,
            ForStatement loop => loop.Body,
            var loop => Assert.IsType<DoWhileStatement>(loop).Body,
        };
        Assert.Null(body.OpenBrace);
        Assert.Null(body.CloseBrace);
        Assert.Equal(only.Span.Start, Assert.Single(body.Statements).Span.Start);
    }

    [Fact]
    public void Parse_LetLocal_IsALocalDeclarationStatement()
    {
        var local = Assert.IsType<LocalDeclarationStatement>(ParseStatement("let x: Int = 1"));

        Assert.True(local.IsLet);
        Assert.False(local.IsVar);
        Assert.Equal("x", local.Name.Value);
        Assert.NotNull(local.Type);
        Assert.IsType<LiteralExpression>(local.Initializer);
    }

    [Fact]
    public void Parse_VarLocalWithoutInitializer_IsALocalDeclarationStatement()
    {
        var local = Assert.IsType<LocalDeclarationStatement>(ParseStatement("var y: Int"));

        Assert.True(local.IsVar);
        Assert.Equal("y", local.Name.Value);
        Assert.Null(local.Initializer);
    }

    [Fact]
    public void Parse_LocalFunction_IsADeclarationStatement()
    {
        var statement = Assert.IsType<DeclarationStatement>(ParseStatement("func inner() { }"));

        Assert.IsType<FunctionDeclaration>(statement.Declaration);
    }

    [Theory]
    [InlineData("x = 1", AssignmentOperatorKind.Assign)]
    [InlineData("x += 1", AssignmentOperatorKind.AddAssign)]
    [InlineData("x -= 1", AssignmentOperatorKind.SubtractAssign)]
    [InlineData("x *= 1", AssignmentOperatorKind.MultiplyAssign)]
    [InlineData("x /= 1", AssignmentOperatorKind.DivideAssign)]
    [InlineData("x %= 1", AssignmentOperatorKind.ModuloAssign)]
    public void Parse_Assignment_IsAnAssignmentStatement(string source, Enum expected)
    {
        var assignment = Assert.IsType<AssignmentStatement>(ParseStatement(source));

        Assert.Equal(expected, (Enum)assignment.Kind);
        Assert.Equal("x", Assert.IsType<IdentifierExpression>(assignment.Target).Name);
        Assert.IsType<LiteralExpression>(assignment.Value);
    }

    [Fact]
    public void Parse_Call_IsAnExpressionStatement()
    {
        var statement = Assert.IsType<ExpressionStatement>(ParseStatement("f()"));

        Assert.IsType<CallExpression>(statement.Expression);
    }

    [Theory]
    [InlineData("let x = while c { }", "'while'")]
    [InlineData("let x = do { } while c", "'do'")]
    [InlineData("let x = for i in items { }", "'for'")]
    public void Parse_LoopInExpressionPosition_IsASyntaxError(string source, string token)
    {
        var block = ParseBlock(source, out var diagnostics);

        // The statement is abandoned at the loop keyword, so the mistake is reported once there.
        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.UnexpectedToken, only.Descriptor);
        Assert.Equal($"Unexpected {token}", only.Message);
        Assert.Equal(block.OpenBrace?.Span.End + 1 + "let x = ".Length, only.Span.Start);
        AssertAbandoned(block, source);
    }

    [Theory]
    [InlineData("let x = outer@ while c { }", "'while'")]
    [InlineData("let x = outer@ do { } while c", "'do'")]
    [InlineData("let x = outer@ for i in items { }", "'for'")]
    public void Parse_LabeledLoopInExpressionPosition_IsASyntaxError(string source, string token)
    {
        var block = ParseBlock(source, out var diagnostics);

        // The statement is abandoned at the loop keyword, so the mistake is reported once there.
        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.UnexpectedToken, only.Descriptor);
        Assert.Equal($"Unexpected {token}", only.Message);
        Assert.Equal(block.OpenBrace?.Span.End + 1 + "let x = outer@ ".Length, only.Span.Start);
        AssertAbandoned(block, source);
    }

    /// <summary>
    /// Asserts that the only statement of <paramref name="block"/> is abandoned whole: one
    /// error that spans and keeps every token of <paramref name="source"/>.
    /// </summary>
    private static void AssertAbandoned(Block block, string source)
    {
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(block.Statements));
        var error = Assert.IsType<ErrorExpression>(statement.Expression);
        var start = block.Span.Start + "{ ".Length;
        var end = start + source.Length;
        Assert.Equal(TextSpan.FromBounds(start, end), error.Span);
        Assert.Equal(start, error.SkippedTokens[0].Span.Start);
        Assert.Equal(end, error.SkippedTokens[^1].Span.End);
    }

    [Theory]
    [InlineData("return x = 2", "'='", 9)]
    [InlineData("return n += 1", "'+='", 9)]
    [InlineData("return@F x -= 1", "'-='", 11)]
    [InlineData("return x = y = 2", "'='", 9)]
    [InlineData("throw e = f", "'='", 8)]
    [InlineData("c ? 1 : return x = 2", "'='", 17)]
    [InlineData("c ? return x = 2 : 1", "'='", 13)]
    [InlineData("(return x = 2)", "'='", 10)]
    public void Parse_AssignmentAfterTheValueOfAJump_IsReportedAtItsOperator(string source, string token, int column)
    {
        var block = ParseBlock(source, out var diagnostics);

        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.UnexpectedToken, only.Descriptor);
        Assert.Equal($"Unexpected {token}", only.Message);
        Assert.Equal(block.OpenBrace?.Span.End + 1 + column, only.Span.Start);
        AssertAbandoned(block, source);
    }

    [Theory]
    [InlineData("let x = c ? while c { } : 1", "'while'", 12)]
    [InlineData("let x = c ? do { } while c : 1", "'do'", 12)]
    [InlineData("let x = c ? for i in items { } : 1", "'for'", 12)]
    [InlineData("let x = c ? outer@ while c { } : 1", "'while'", 19)]
    [InlineData("let x = c ? 1 : while c { }", "'while'", 16)]
    [InlineData("let x = c ? 1 : do { } while c", "'do'", 16)]
    [InlineData("let x = c ? 1 : for i in items { }", "'for'", 16)]
    [InlineData("let x = c ? 1 : outer@ for i in items { }", "'for'", 23)]
    public void Parse_LoopInTernaryBranch_IsReportedOnce(string source, string token, int column)
    {
        var block = ParseBlock(source, out var diagnostics);

        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.UnexpectedToken, only.Descriptor);
        Assert.Equal($"Unexpected {token}", only.Message);
        Assert.Equal(block.OpenBrace?.Span.End + 1 + column, only.Span.Start);
        AssertAbandoned(block, source);
    }

    [Theory]
    [InlineData("let y = foo@ 3", "'3'", 13)]
    [InlineData("foo@ println(1)", "'println'", 5)]
    [InlineData("Print(a@)", "')'", 8)]
    [InlineData("let x = a@", "'}'", 11)]
    [InlineData("let y = foo@ \"a\"", "string", 13)]
    [InlineData("let y = foo@ -1", "'-'", 13)]
    [InlineData("let y = foo@ (1 + 2)", "'('", 13)]
    [InlineData("let y = foo@ { 1 }", "'{'", 13)]
    [InlineData("let y = foo@ if c { 1 } else { 2 }", "'if'", 13)]
    [InlineData("let y = foo@ if", "'if'", 13)]
    [InlineData("let y = F(foo@ 1, 2)", "'1'", 15)]
    [InlineData("let y = c ? foo@ 1 : 2", "'1'", 17)]
    [InlineData("while foo@ x { }", "'x'", 11)]
    [InlineData("when { foo@ x -> 1; else -> 2 }", "'x'", 12)]
    [InlineData("when x { foo@ 1 -> 1; else -> 2 }", "'1'", 14)]
    [InlineData("foo@ x = 1", "'x'", 5)]
    [InlineData("let y = foo@ a == 1", "'a'", 13)]
    [InlineData("let y = foo@ a != 1", "'a'", 13)]
    [InlineData("let y = foo@ a <= 1", "'a'", 13)]
    [InlineData("let y = foo@ a === b", "'a'", 13)]
    [InlineData("while foo@ a >= 1 { }", "'a'", 11)]
    [InlineData("foo@ x!!= 1", "'x'", 5)]
    [InlineData("for i in foo@ a..<b { }", "'a'", 14)]
    [InlineData("let y = \"${foo@ n}\"\nG()", "'n'", 16)]
    [InlineData("let y = \"a${foo@ (n)}b\"\nG()", "'('", 17)]
    [InlineData("let y = foo@ \"a${n}b\"\nG()", "string", 13)]
    public void Parse_LabelWithoutLoop_IsReportedOnce(string source, string found, int column)
    {
        var block = ParseBlock(source, out var diagnostics);

        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedLoopAfterLabel, only.Descriptor);
        Assert.Equal($"Expected 'for', 'while', or 'do' after label, got {found}", only.Message);
        Assert.Equal(block.OpenBrace?.Span.End + 1 + column, only.Span.Start);
    }

    [Theory]
    [InlineData("let y = \"${foo@ n}\"")]
    [InlineData("let y = \"a${foo@ (n)}b\"")]
    [InlineData("let y = foo@ \"a${n}b\"")]
    public void Parse_LabelWithoutLoopAndStrings_StatementOnTheNextLineStillParses(string source)
    {
        var block = ParseBlock(source + "\nG()", out _);

        Assert.Collection(block.Statements,
            statement => Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(statement).Expression),
            statement => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(statement).Expression));
    }

    [Theory]
    [InlineData("let x = foo@ 3")]
    [InlineData("let x = foo@")]
    [InlineData("let x = foo@ \"a\"")]
    [InlineData("let x = foo@ -1")]
    [InlineData("let x = foo@ (1 + 2)")]
    [InlineData("let x = foo@ { 1 }")]
    [InlineData("let x = foo@ if c { 1 } else { 2 }")]
    [InlineData("foo@ x!!= 1")]
    public void Parse_LabelWithoutLoop_AbandonsTheStatement(string source)
    {
        var block = ParseBlock(source, out _);

        AssertAbandoned(block, source);
    }

    [Fact]
    public void Parse_LambdaBody_HoldsStatements()
    {
        var lambda = ParseLambda("{ x -> let y = x * 2; y }", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Collection(lambda.Statements,
            statement => Assert.IsType<LocalDeclarationStatement>(statement),
            statement => Assert.IsType<ExpressionStatement>(statement));
    }

    [Fact]
    public void Parse_LambdaBodyAssignment_IsAnAssignmentStatement()
    {
        var lambda = ParseLambda("{ x -> n += x }", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.IsType<AssignmentStatement>(Assert.Single(lambda.Statements));
    }

    [Fact]
    public void Parse_ImplicitParameterLambdaBodyLoop_IsALoopStatement()
    {
        var lambda = ParseLambda("{ while c { } }", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.IsType<WhileStatement>(Assert.Single(lambda.Statements));
    }

    [Fact]
    public void Parse_LambdaBodyLabeledWhile_KeepsItsLabel()
    {
        var lambda = ParseLambda("{ outer@ while c { break@outer } }", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal("outer", Assert.IsType<WhileStatement>(Assert.Single(lambda.Statements)).Label?.Value);
    }

    [Fact]
    public void Parse_LambdaBodyLabeledFor_KeepsItsLabel()
    {
        var lambda = ParseLambda("{ x -> l@ for i in x { } }", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal("l", Assert.IsType<ForStatement>(Assert.Single(lambda.Statements)).Label?.Value);
    }

    [Fact]
    public void Parse_LambdaBodyStatementsOnOneLine_NeedASeparator()
    {
        ParseLambda("{ a b }", out var diagnostics);

        var only = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.MissingSeparator, only.Descriptor);
        Assert.Equal("Consecutive statements on a line must be separated by ';' or a newline", only.Message);
    }

    /// <summary>
    /// Parses <paramref name="lambda"/> as the argument of a call and returns it.
    /// </summary>
    private static LambdaExpression ParseLambda(string lambda, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(ParseBlock($"f({lambda})", out diagnostics).Statements));
        var call = Assert.IsType<CallExpression>(statement.Expression);
        return Assert.IsType<LambdaExpression>(Assert.Single(call.Arguments).Expression);
    }

    #endregion
}
