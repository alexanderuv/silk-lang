using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for control flow expression and statement parsing.
/// Tasks: T151-T159
/// </summary>
public sealed class ParserControlFlowTests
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

    private static Silk.Compiler.Syntax.Nodes.Other.CompilationUnit ParseUnit(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        return unit;
    }

    /// <summary>
    /// The statements of the first function's block body.
    /// </summary>
    private static System.Collections.Immutable.ImmutableArray<Statement> MainStatements(Silk.Compiler.Syntax.Nodes.Other.CompilationUnit unit)
    {
        var function = Assert.IsType<Silk.Compiler.Syntax.Nodes.Declarations.FunctionDeclaration>(unit.Declarations[0]);
        return Assert.IsType<Silk.Compiler.Syntax.Nodes.Declarations.BlockFunctionBody>(function.Body).Block.Statements;
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node)
        => node.Children.SelectMany(child => Descendants(child).Prepend(child));

    #region T151: If Expression Tests

    [Fact]
    public void Parse_SimpleIfExpression()
    {
        var expr = ParseExpression("if a { b }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        Assert.IsType<IdentifierExpression>(ifExpr.Condition);
        Assert.NotNull(ifExpr.ThenBranch);
        Assert.Null(ifExpr.ElseKeyword);
        Assert.Null(ifExpr.ElseBranch);
    }

    [Fact]
    public void Parse_IfElseExpression()
    {
        var expr = ParseExpression("if a { b } else { c }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        Assert.IsType<IdentifierExpression>(ifExpr.Condition);
        Assert.NotNull(ifExpr.ThenBranch);
        Assert.NotNull(ifExpr.ElseKeyword);
        Assert.NotNull(ifExpr.ElseBranch);
    }

    [Fact]
    public void Parse_IfElseIfExpression()
    {
        var expr = ParseExpression("if a { b } else if c { d } else { e }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        Assert.NotNull(ifExpr.ThenBranch);
        Assert.NotNull(ifExpr.ElseBranch);

        // else branch should be another if expression
        var elseIf = Assert.IsType<IfExpression>(ifExpr.ElseBranch);
        Assert.IsType<IdentifierExpression>(elseIf.Condition);
        Assert.NotNull(elseIf.ElseBranch);
    }

    [Fact]
    public void Parse_IfWithComparisonCondition()
    {
        var expr = ParseExpression("if a > b { c }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        var condition = Assert.IsType<BinaryExpression>(ifExpr.Condition);
        Assert.Equal(BinaryOperatorKind.GreaterThan, condition.Operator.Kind);
    }

    [Fact]
    public void Parse_IfWithLogicalCondition()
    {
        var expr = ParseExpression("if a && b { c }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        var condition = Assert.IsType<BinaryExpression>(ifExpr.Condition);
        Assert.Equal(BinaryOperatorKind.And, condition.Operator.Kind);
    }

    [Fact]
    public void Parse_IfWithExpressionBody()
    {
        var expr = ParseExpression("if a { 1 + 2 }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        Assert.NotNull(ifExpr.ThenBranch);
    }

    [Fact]
    public void Parse_NestedIfExpressions()
    {
        var expr = ParseExpression("if a { if b { c } }");

        var outer = Assert.IsType<IfExpression>(expr);
        Assert.NotNull(outer.ThenBranch);
    }

    [Fact]
    public void Parse_IfWithMemberAccessCondition()
    {
        var expr = ParseExpression("if item.isTerminal { break }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        var condition = Assert.IsType<MemberAccessExpression>(ifExpr.Condition);
        Assert.Equal("item", Assert.IsType<IdentifierExpression>(condition.Target).Name);
        Assert.Equal("isTerminal", condition.Name);
    }

    /// <summary>The braces after the tested type are the body, not a trailing lambda.</summary>
    [Theory]
    [InlineData("if x is Dog { }", false, "Dog")]
    [InlineData("if x !is Dog { }", true, "Dog")]
    [InlineData("if x is Kennel.Dog { }", false, "Kennel.Dog")]
    public void Parse_IfWithTypeTest_BraceIsBody(string source, bool isNegated, string type)
    {
        var ifExpr = Assert.IsType<IfExpression>(ParseExpression(source));

        var condition = Assert.IsType<IsExpression>(ifExpr.Condition);
        Assert.Equal("x", Assert.IsType<IdentifierExpression>(condition.Expression).Name);
        Assert.Equal(isNegated, condition.IsNegated);
        Assert.Equal(type, SourceText.From(source).GetText(condition.Type.Span));
        Assert.Empty(Assert.IsType<Block>(ifExpr.ThenBranch).Statements);
    }

    [Fact]
    public void Parse_IfWithCallCondition_BraceIsBody()
    {
        // The { after filter() should be the if body, not a trailing lambda
        var expr = ParseExpression("if items.filter(predicate) { break }");

        var ifExpr = Assert.IsType<IfExpression>(expr);
        var condition = Assert.IsType<CallExpression>(ifExpr.Condition);
        var target = Assert.IsType<MemberAccessExpression>(condition.Callee);
        Assert.Equal("filter", target.Name);
        Assert.Null(condition.TrailingLambda); // Should NOT have trailing lambda
        Assert.NotNull(ifExpr.ThenBranch);
    }

    [Fact]
    public void Parse_WhileWithMemberAccessCondition()
    {
        var statement = ParseStatement("while item.hasNext { break }");

        var whileStmt = Assert.IsType<WhileStatement>(statement);
        var condition = Assert.IsType<MemberAccessExpression>(whileStmt.Condition);
        Assert.Equal("hasNext", condition.Name);
    }

    [Fact]
    public void Parse_ForWithMemberAccessIterable()
    {
        var statement = ParseStatement("for x in items.filtered { break }");

        var forStmt = Assert.IsType<ForStatement>(statement);
        var iterable = Assert.IsType<MemberAccessExpression>(forStmt.Iterable);
        Assert.Equal("filtered", iterable.Name);
    }

    #endregion

    #region T152: When Expression Tests

    [Fact]
    public void Parse_WhenExpressionWithSubject()
    {
        var expr = ParseExpression("when x { 1 -> a; 2 -> b }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.NotNull(whenExpr.Subject);
        Assert.Equal(2, whenExpr.Entries.Length);
    }

    [Fact]
    public void Parse_WhenExpressionWithoutSubject()
    {
        var expr = ParseExpression("when { a > 0 -> x; a < 0 -> y }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Null(whenExpr.Subject);
        Assert.Equal(2, whenExpr.Entries.Length);
    }

    [Fact]
    public void Parse_WhenExpressionWithElse()
    {
        var expr = ParseExpression("when x { 1 -> a; else -> b }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Equal(2, whenExpr.Entries.Length);
        Assert.True(whenExpr.Entries[^1].IsElse);
    }

    [Fact]
    public void Parse_WhenExpressionWithBlockBody()
    {
        var expr = ParseExpression("when x { 1 -> { a }; 2 -> { b } }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Equal(2, whenExpr.Entries.Length);
    }

    [Fact]
    public void Parse_WhenExpressionWithSemicolonSeparators()
    {
        // Semicolons separate branches, not commas
        var expr = ParseExpression("when x { 1 -> a; 2 -> b; 3 -> c }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Equal(3, whenExpr.Entries.Length);
    }

    [Fact]
    public void Parse_WhenExpressionArrowNotConfusedWithSubtraction()
    {
        // Verify that 1 -> a parses as condition 1 with body a,
        // not as condition (1 - something)
        var expr = ParseExpression("when { 1 -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Single(whenExpr.Entries);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<ExpressionWhenCondition>(entry.Conditions[0]);
        // Key assertion: the condition is a literal 1, NOT a binary expression (1 - ...)
        Assert.IsType<LiteralExpression>(condition.Expression);
    }

    [Fact]
    public void Parse_WhenExpressionWithSubtractionInCondition()
    {
        // Ensure subtraction still works when not followed by >
        var expr = ParseExpression("when { a - b == 0 -> x }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<ExpressionWhenCondition>(entry.Conditions[0]);
        // The condition should be (a - b) == 0
        var binary = Assert.IsType<BinaryExpression>(condition.Expression);
        Assert.Equal(BinaryOperatorKind.Equals, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_WhenExpressionWithComparisonCondition()
    {
        // x < 10 -> "small" - the comparison should parse, then arrow
        var expr = ParseExpression("when { x < 10 -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Single(whenExpr.Entries);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<ExpressionWhenCondition>(entry.Conditions[0]);
        // Key assertion: the condition is x < 10, a binary expression
        var binary = Assert.IsType<BinaryExpression>(condition.Expression);
        Assert.Equal(BinaryOperatorKind.LessThan, binary.Operator.Kind);
    }

    #endregion

    #region T153: When Entry Tests

    [Fact]
    public void Parse_WhenEntryWithSingleCondition()
    {
        var expr = ParseExpression("when x { 1 -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        Assert.Single(entry.Conditions);
    }

    [Fact]
    public void Parse_WhenEntryWithMultipleConditions()
    {
        var expr = ParseExpression("when x { 1, 2, 3 -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        Assert.Equal(3, entry.Conditions.Count);
    }

    [Fact]
    public void Parse_WhenEntryWithIsCondition()
    {
        var expr = ParseExpression("when x { is String -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<IsWhenCondition>(entry.Conditions[0]);
        Assert.False(condition.IsNegated);
    }

    [Fact]
    public void Parse_WhenEntryWithInCondition()
    {
        var expr = ParseExpression("when x { in items -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<InWhenCondition>(entry.Conditions[0]);
        Assert.False(condition.IsNegated);
    }

    [Fact]
    public void Parse_WhenEntryWithNegatedIsCondition()
    {
        var expr = ParseExpression("when x { !is String -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<IsWhenCondition>(entry.Conditions[0]);
        Assert.True(condition.IsNegated);
    }

    [Theory]
    [InlineData("is Int?", false)]
    [InlineData("!is Int?", true)]
    public void Parse_WhenEntryWithNullableIsCondition(string source, bool isNegated)
    {
        var expr = ParseExpression($"when (x) {{ {source} -> a }}");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var condition = Assert.IsType<IsWhenCondition>(Assert.Single(whenExpr.Entries[0].Conditions));
        Assert.Equal(isNegated, condition.IsNegated);
        AssertNullableInt(condition.Type);
    }

    [Fact]
    public void Parse_WhenEntryWithNullableIsConditionsInAList()
    {
        var expr = ParseExpression("when (x) { is Int?, 1, !is Int?, is Int -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        Assert.Collection(whenExpr.Entries[0].Conditions,
            first => AssertNullableInt(Assert.IsType<IsWhenCondition>(first).Type),
            second => Assert.IsType<ExpressionWhenCondition>(second),
            third =>
            {
                var condition = Assert.IsType<IsWhenCondition>(third);
                Assert.True(condition.IsNegated);
                AssertNullableInt(condition.Type);
            },
            fourth => Assert.IsType<SimpleTypeSyntax>(Assert.IsType<IsWhenCondition>(fourth).Type));
    }

    private static void AssertNullableInt(TypeSyntax type)
    {
        var nullable = Assert.IsType<NullableTypeSyntax>(type);
        Assert.Equal("Int", Assert.IsType<SimpleTypeSyntax>(nullable.ElementType).Name.Value);
    }

    [Fact]
    public void Parse_WhenEntryWithNegatedInCondition()
    {
        var expr = ParseExpression("when x { !in items -> a }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<InWhenCondition>(entry.Conditions[0]);
        Assert.True(condition.IsNegated);
    }

    [Fact]
    public void Parse_WhenEntryWithExpressionCondition()
    {
        var expr = ParseExpression("when { a > 0 -> x }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        var condition = Assert.IsType<ExpressionWhenCondition>(entry.Conditions[0]);
        Assert.IsType<BinaryExpression>(condition.Expression);
    }

    [Fact]
    public void Parse_WhenElseEntry()
    {
        var expr = ParseExpression("when x { else -> default }");

        var whenExpr = Assert.IsType<WhenExpression>(expr);
        var entry = whenExpr.Entries[0];
        Assert.True(entry.IsElse);
    }

    #endregion

    #region T157: Labeled Control Flow Tests

    [Fact]
    public void Parse_LabeledLoop()
    {
        var statement = ParseStatement("outer@ for i in items { }");

        // The label should be associated with the for loop
        var forStmt = Assert.IsType<ForStatement>(statement);
        Assert.NotNull(forStmt.Label);
        Assert.Equal("outer", forStmt.Label?.Value?.ToString());
    }

    [Fact]
    public void Parse_BreakWithLabel()
    {
        var expr = ParseExpression("break@outer");

        var breakExpr = Assert.IsType<BreakExpression>(expr);
        Assert.NotNull(breakExpr.Label);
        Assert.Equal("outer", breakExpr.Label?.Value?.ToString());
    }

    [Fact]
    public void Parse_ContinueWithLabel()
    {
        var expr = ParseExpression("continue@outer");

        var continueExpr = Assert.IsType<ContinueExpression>(expr);
        Assert.NotNull(continueExpr.Label);
        Assert.Equal("outer", continueExpr.Label?.Value?.ToString());
    }

    #endregion

    #region T158: Jump Expression Tests

    [Fact]
    public void Parse_ReturnWithValue()
    {
        var expr = ParseExpression("return 42");

        var returnExpr = Assert.IsType<ReturnExpression>(expr);
        Assert.NotNull(returnExpr.Value);
        var literal = Assert.IsType<LiteralExpression>(returnExpr.Value);
        Assert.Equal(42, literal.Value);
    }

    [Fact]
    public void Parse_ReturnWithoutValue()
    {
        var expr = ParseExpression("return");

        var returnExpr = Assert.IsType<ReturnExpression>(expr);
        Assert.Null(returnExpr.Value);
    }

    [Fact]
    public void Parse_WhenBody_IsAFullExpression()
    {
        var when = Assert.IsType<WhenExpression>(ParseExpression("when { a -> b > c && d; else -> x ?? y }"));
        Assert.IsType<BinaryExpression>(when.Entries[0].Body);
        Assert.IsType<BinaryExpression>(when.Entries[1].Body);
    }

    [Fact]
    public void Parse_WhenBody_MayBeALabeledLoop()
    {
        var when = Assert.IsType<WhenExpression>(ParseExpression("when { a -> outer@ while c { break@outer }; else -> G() }"));
        var loop = Assert.IsType<WhileStatement>(when.Entries[0].Body);
        Assert.Equal("outer", loop.Label?.Value);
    }

    [Fact]
    public void Parse_WhenBody_MayBeAnAssignment()
    {
        var when = Assert.IsType<WhenExpression>(ParseExpression("when { a -> x = 1; else -> x += 2 }"));
        Assert.IsType<AssignmentStatement>(when.Entries[0].Body);
        Assert.IsType<AssignmentStatement>(when.Entries[1].Body);
    }

    [Fact]
    public void Parse_WhenBody_StopsAtAnInConditionOnTheNextLine()
    {
        var when = Assert.IsType<WhenExpression>(ParseExpression("""
            when x {
                1 -> a + b
                in 2...3 -> c
                !in 4...5 -> d
            }
            """));
        Assert.Equal(3, when.Entries.Length);
        Assert.IsType<BinaryExpression>(when.Entries[0].Body);
        Assert.IsType<InWhenCondition>(when.Entries[1].Conditions[0]);
        Assert.IsType<InWhenCondition>(when.Entries[2].Conditions[0]);
    }

    [Theory]
    [InlineData("if y { A() }")]
    [InlineData("if y { A() } else if z { B() }")]
    public void Parse_ElseWithAnArrow_AfterAnIf_StartsAWhenEntry(string body)
    {
        var when = Assert.IsType<WhenExpression>(ParseWithoutErrors($"when x {{\n    1 -> {body}\n    else -> C()\n}}"));

        Assert.Equal(2, when.Entries.Length);
        Assert.IsType<IfExpression>(when.Entries[0].Body);
        Assert.True(when.Entries[1].IsElse);
    }

    [Fact]
    public void Parse_ElseWithoutAnArrow_OnTheNextLine_ContinuesTheIfInAWhenEntry()
    {
        var when = Assert.IsType<WhenExpression>(ParseWithoutErrors("when x {\n    1 -> if y { A() }\n    else { B() }\n    else -> C()\n}"));

        Assert.Equal(2, when.Entries.Length);
        Assert.IsType<Block>(Assert.IsType<IfExpression>(when.Entries[0].Body).ElseBranch);
    }

    [Fact]
    public void Parse_ElseWithAnArrow_AfterAnIfOnItsLine_NeedsASeparator()
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("when x { 1 -> if y { A() } else -> C() }")));
        parser.ParseExpression();
        Assert.Equal("Consecutive 'when' entries on a line must be separated by ';' or a newline", Assert.Single(parser.Diagnostics).Message);
    }

    private static Expression ParseWithoutErrors(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var expression = parser.ParseExpression();
        Assert.Empty(parser.Diagnostics);
        return expression;
    }

    [Theory]
    [InlineData("when { a -> 1 b -> 2 }")]
    [InlineData("when { a -> x = 1 b -> x = 2 }")]
    public void Parse_TwoWhenEntriesOnOneLineWithoutSemicolon_IsAnError(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.ParseExpression();
        Assert.Contains(parser.Diagnostics, d => d.Message == "Consecutive 'when' entries on a line must be separated by ';' or a newline");
    }

    [Fact]
    public void Parse_ReturnWithLabel()
    {
        var returnExpr = Assert.IsType<ReturnExpression>(ParseExpression("return@outer"));
        Assert.Equal("outer", Assert.NotNull(returnExpr.Label).Value);
        Assert.Null(returnExpr.Value);
    }

    [Fact]
    public void Parse_ReturnWithLabelAndValue()
    {
        var returnExpr = Assert.IsType<ReturnExpression>(ParseExpression("return@outer 42"));
        Assert.Equal("outer", Assert.NotNull(returnExpr.Label).Value);
        Assert.Equal(42, Assert.IsType<LiteralExpression>(returnExpr.Value).Value);
        Assert.Equal(0, returnExpr.Span.Start);
        Assert.Equal("return@outer 42".Length, returnExpr.Span.End);
    }

    [Fact]
    public void Parse_ReturnWithoutLabel_HasNoLabel()
    {
        Assert.Null(Assert.IsType<ReturnExpression>(ParseExpression("return 1")).Label);
    }

    [Fact]
    public void Parse_ReturnFollowedByNewline_HasNoValue()
    {
        var unit = ParseUnit("""
            func Main() {
                return
                Print(1)
            }
            """);
        var statements = MainStatements(unit);
        Assert.Equal(2, statements.Length);
        Assert.Null(Assert.IsType<ReturnExpression>(Assert.IsType<ExpressionStatement>(statements[0]).Expression).Value);
    }

    [Theory]
    [InlineData("F(return)")]
    [InlineData("F(return, 1)")]
    [InlineData("a[return]")]
    public void Parse_ReturnBeforeClosingOrSeparatingToken_HasNoValue(string source)
    {
        var returnExpr = Descendants(ParseExpression(source)).OfType<ReturnExpression>().Single();
        Assert.Null(returnExpr.Value);
    }

    [Fact]
    public void Parse_BreakWithoutLabel()
    {
        var expr = ParseExpression("break");

        var breakExpr = Assert.IsType<BreakExpression>(expr);
        Assert.Null(breakExpr.Label);
    }

    [Fact]
    public void Parse_ContinueWithoutLabel()
    {
        var expr = ParseExpression("continue");

        var continueExpr = Assert.IsType<ContinueExpression>(expr);
        Assert.Null(continueExpr.Label);
    }

    [Fact]
    public void Parse_ThrowExpression()
    {
        var expr = ParseExpression("throw error");

        var throwExpr = Assert.IsType<ThrowExpression>(expr);
        Assert.NotNull(throwExpr.Expression);
        Assert.IsType<IdentifierExpression>(throwExpr.Expression);
    }

    [Fact]
    public void Parse_ThrowWithNewExpression()
    {
        var expr = ParseExpression("throw Exception()");

        var throwExpr = Assert.IsType<ThrowExpression>(expr);
        Assert.NotNull(throwExpr.Expression);
        Assert.IsType<CallExpression>(throwExpr.Expression);
    }

    /// <summary>
    /// The value of a jump ends at the '{' of the body too (rule 5.5.12), but not at one in parentheses.
    /// </summary>
    [Theory]
    [InlineData("if a ?? throw E(1) { b }", "throw E(1)")]
    [InlineData("while a ?? throw E(1) { b }", "throw E(1)")]
    [InlineData("for i in 0...a ?? throw E(1) { b }", "throw E(1)")]
    [InlineData("when a ?? throw E(1) { x -> b }", "throw E(1)")]
    [InlineData("if a ?? throw e.Inner { b }", "throw e.Inner")]
    [InlineData("if a ?? return F(1) { b }", "return F(1)")]
    [InlineData("if a ?? return { b }", "return")]
    [InlineData("while a ?? return { b }", "return")]
    [InlineData("when a ?? return { x -> b }", "return")]
    [InlineData("if a ?? (return { c }) { b }", "return { c }")]
    [InlineData("if a ?? (throw E(1) { c }) { b }", "throw E(1) { c }")]
    public void ValueOfAJumpInACondition_EndsAtTheBody(string statement, string jump)
    {
        var found = Descendants(ParseStatement(statement)).Single(static node => node is ThrowExpression or ReturnExpression);
        Assert.Equal(jump, statement.Substring(found.Span.Start - BodyStart, found.Span.Length));
    }

    /// <summary>
    /// The operand extends as far as it can, and starts on the line of the <c>throw</c>.
    /// </summary>
    [Theory]
    [InlineData("throw a ?? b", "throw a ?? b")]
    [InlineData("throw c ? a : b", "throw c ? a : b")]
    [InlineData("s ?? throw a ?? b", "throw a ?? b")]
    [InlineData("c ? throw A() : 1", "throw A()")]
    [InlineData("c ? 1 : throw a ?? b", "throw a ?? b")]
    [InlineData("F(throw a ?? b, 1)", "throw a ?? b")]
    [InlineData("(throw a) ?? b", "throw a")]
    [InlineData("F(throw a\n- b)", "throw a\n- b")]
    public void OperandOfThrow_ExtendsAsFarAsPossible(string source, string thrown)
    {
        var expression = ParseExpression(source);
        var found = Descendants(expression).Prepend(expression).OfType<ThrowExpression>().Single();
        Assert.Equal(thrown, source.Substring(found.Span.Start, found.Span.Length));
    }

    /// <summary>
    /// <c>return</c> and <c>throw</c> end without a value in the same places (rule 6.27).
    /// </summary>
    [Theory]
    [InlineData("{jump}\nA()", false)]
    [InlineData("{jump}; A()", false)]
    [InlineData("{jump}\nx = 5", false)]
    [InlineData("{jump}\nwhile c { }", false)]
    [InlineData("let x = a ?? {jump}\nA()", false)]
    [InlineData("when c { 1 -> {jump}\n2 -> A() }", false)]
    [InlineData("if c { {jump} } else { A() }", false)]
    [InlineData("let x = c ? {jump} : 1", false)]
    [InlineData("F({jump}, 1)", false)]
    [InlineData("a[{jump}]", false)]
    [InlineData("if a ?? {jump} { b }", false)]
    [InlineData("{jump} A()", true)]
    [InlineData("F({jump}\nA())", true)]
    public void Jump_EndsWhereItHasNoValue(string statement, bool hasValue)
    {
        foreach (var jump in (string[])["return", "throw"])
        {
            var value = Descendants(ParseStatement($"if c {{\n{statement.Replace("{jump}", jump, StringComparison.Ordinal)}\n}}")).Select(static node => node switch
            {
                ReturnExpression found => (IsJump: true, Value: found.Value),
                ThrowExpression found => (IsJump: true, Value: found.Expression),
                _ => (IsJump: false, Value: null),
            }).Single(static found => found.IsJump).Value;
            Assert.Equal(hasValue, value is CallExpression);
            Assert.Equal(hasValue, value is not null);
        }
    }

    #endregion

    #region T159: Try/Catch/Finally Expression Tests

    [Fact]
    public void Parse_TryWithCatch()
    {
        var expr = ParseExpression("try { a } catch e: Exception { b }");

        var tryExpr = Assert.IsType<TryExpression>(expr);
        Assert.NotNull(tryExpr.Body);
        Assert.Single(tryExpr.CatchClauses);
        Assert.Null(tryExpr.FinallyClause);
    }

    [Fact]
    public void Parse_TryWithMultipleCatches()
    {
        var expr = ParseExpression("try { a } catch e: IOException { b } catch e: Exception { c }");

        var tryExpr = Assert.IsType<TryExpression>(expr);
        Assert.NotNull(tryExpr.Body);
        Assert.Equal(2, tryExpr.CatchClauses.Length);
    }

    [Fact]
    public void Parse_TryWithFinally()
    {
        var expr = ParseExpression("try { a } finally { b }");

        var tryExpr = Assert.IsType<TryExpression>(expr);
        Assert.NotNull(tryExpr.Body);
        Assert.Empty(tryExpr.CatchClauses);
        Assert.NotNull(tryExpr.FinallyClause);
    }

    [Fact]
    public void Parse_TryWithCatchAndFinally()
    {
        var expr = ParseExpression("try { a } catch e: Exception { b } finally { c }");

        var tryExpr = Assert.IsType<TryExpression>(expr);
        Assert.NotNull(tryExpr.Body);
        Assert.Single(tryExpr.CatchClauses);
        Assert.NotNull(tryExpr.FinallyClause);
    }

    [Fact]
    public void Parse_CatchClauseWithParameter()
    {
        var expr = ParseExpression("try { a } catch e: Exception { b }");

        var tryExpr = Assert.IsType<TryExpression>(expr);
        var catchClause = tryExpr.CatchClauses[0];
        Assert.NotNull(catchClause.Name);
        Assert.NotNull(catchClause.ExceptionType);
    }

    [Fact]
    public void Parse_CatchClauseWithoutParameter()
    {
        var expr = ParseExpression("try { a } catch { b }");

        var tryExpr = Assert.IsType<TryExpression>(expr);
        var catchClause = tryExpr.CatchClauses[0];
        Assert.Null(catchClause.Name);
        Assert.Null(catchClause.ExceptionType);
    }

    [Fact]
    public void PartsOfATry_HaveTheirSpans()
    {
        const string Source = "F(try { a } catch e: N.E { b } catch { c } finally { d })";
        var attempt = Assert.Single(Descendants(ParseExpression(Source)).OfType<TryExpression>());

        Assert.Equal(
            ["try { a } catch e: N.E { b } catch { c } finally { d }", "{ a }", "catch e: N.E { b }", "N.E", "{ b }", "catch { c }", "{ c }", "finally { d }", "{ d }"],
            new SyntaxNode?[] { attempt, attempt.Body }
                .Concat(attempt.CatchClauses.SelectMany(static clause => new SyntaxNode?[] { clause, clause.ExceptionType, clause.Body }))
                .Concat([attempt.FinallyClause, attempt.FinallyClause?.Body])
                .OfType<SyntaxNode>()
                .Select(static node => Source.Substring(node.Span.Start, node.Span.Length)));
    }

    /// <summary>
    /// What follows the last block applies to the whole <c>try</c> (rule 5.20.1).
    /// </summary>
    [Theory]
    [InlineData("try { a } catch { b }.Length", typeof(MemberAccessExpression))]
    [InlineData("try { a } finally { b }\n    .Length", typeof(MemberAccessExpression))]
    [InlineData("try { a } catch { b }[0]", typeof(IndexExpression))]
    [InlineData("try { a } catch { b }!!", typeof(UnaryExpression))]
    [InlineData("try { a } catch { b } finally { c } + 5", typeof(BinaryExpression))]
    public void SuffixAfterTheLastBlock_AppliesToTheTry(string source, Type whole)
    {
        var expression = ParseExpression(source);

        Assert.IsType(whole, expression);
        Assert.IsType<TryExpression>(expression.Children.First());
    }

    [Fact]
    public void Parse_NestedTryExpressions()
    {
        var expr = ParseExpression("try { try { a } catch { b } } catch { c }");

        var outer = Assert.IsType<TryExpression>(expr);
        Assert.NotNull(outer.Body);
    }

    #endregion
}
