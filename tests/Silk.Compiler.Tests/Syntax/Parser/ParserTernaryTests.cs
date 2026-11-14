using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for the ternary <c>condition ? whenTrue : whenFalse</c>: its shape, its
/// precedence and associativity, how it sits next to the other uses of <c>?</c>, and
/// its errors.
/// </summary>
public sealed class ParserTernaryTests
{
    private static Expression Parse(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var expression = parser.ParseExpression();
        Assert.Empty(parser.Diagnostics);
        return expression;
    }

    private static (CompilationUnit Unit, DiagnosticBag Diagnostics) ParseUnit(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        return (parser.Parse(), parser.Diagnostics);
    }

    private static IReadOnlyList<SyntaxNode> ParseBody(string body)
    {
        var (unit, diagnostics) = ParseUnit($"func F() {{\n{body}\n}}");
        Assert.Empty(diagnostics);
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        return Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements;
    }

    private static string Name(Expression expression) => Assert.IsType<IdentifierExpression>(expression).Name;

    [Fact]
    public void Ternary_HasConditionBranchesAndTokens()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a : b"));

        Assert.Equal("c", Name(ternary.Condition));
        Assert.Equal("a", Name(ternary.WhenTrue));
        Assert.Equal("b", Name(ternary.WhenFalse));
        Assert.Equal(new TextSpan(2, 1), ternary.QuestionToken.Span);
        Assert.Equal(new TextSpan(6, 1), ternary.ColonToken.Span);
        Assert.Equal(new TextSpan(0, 9), ternary.Span);
    }

    [Fact]
    public void Disjunction_BindsTighter_Than_Ternary()
    {
        // a || b ? c : d parses as (a || b) ? c : d
        var ternary = Assert.IsType<TernaryExpression>(Parse("a || b ? c : d"));

        Assert.Equal(BinaryOperatorKind.Or, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
    }

    [Fact]
    public void Comparison_And_Arithmetic_BindTighter_Than_Ternary()
    {
        // n <= 1 ? 1 : n * f(n - 1) parses as (n <= 1) ? 1 : (n * f(n - 1))
        var ternary = Assert.IsType<TernaryExpression>(Parse("n <= 1 ? 1 : n * f(n - 1)"));

        Assert.Equal(BinaryOperatorKind.LessThanOrEqual, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
        Assert.IsType<LiteralExpression>(ternary.WhenTrue);
        Assert.Equal(BinaryOperatorKind.Multiply, Assert.IsType<BinaryExpression>(ternary.WhenFalse).Operator.Kind);
    }

    [Fact]
    public void Ternary_BindsTighter_Than_Assignment()
    {
        // x = c ? a : b parses as x = (c ? a : b)
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(ParseBody("x = c ? a : b")));
        var assignment = Assert.IsType<AssignmentExpression>(statement.Expression);

        Assert.IsType<TernaryExpression>(assignment.Value);
    }

    [Fact]
    public void Ternary_IsRightAssociative()
    {
        // a ? b : c ? d : e parses as a ? b : (c ? d : e)
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ? b : c ? d : e"));

        Assert.Equal("a", Name(ternary.Condition));
        Assert.Equal("b", Name(ternary.WhenTrue));
        var nested = Assert.IsType<TernaryExpression>(ternary.WhenFalse);
        Assert.Equal("c", Name(nested.Condition));
        Assert.Equal("d", Name(nested.WhenTrue));
        Assert.Equal("e", Name(nested.WhenFalse));
    }

    [Fact]
    public void Ternary_NestsInItsTrueBranch()
    {
        // a ? b ? c : d : e parses as a ? (b ? c : d) : e
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ? b ? c : d : e"));

        Assert.IsType<TernaryExpression>(ternary.WhenTrue);
        Assert.Equal("e", Name(ternary.WhenFalse));
    }

    [Fact]
    public void Elvis_InBranches_BindsTighter_Than_Ternary()
    {
        // c ? a ?: b : d ?: e parses as c ? (a ?: b) : (d ?: e)
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a ?: b : d ?: e"));

        Assert.Equal(BinaryOperatorKind.Elvis, Assert.IsType<BinaryExpression>(ternary.WhenTrue).Operator.Kind);
        Assert.Equal(BinaryOperatorKind.Elvis, Assert.IsType<BinaryExpression>(ternary.WhenFalse).Operator.Kind);
    }

    [Fact]
    public void Elvis_InCondition_BindsTighter_Than_Ternary()
    {
        // a ?: b ? c : d parses as (a ?: b) ? c : d
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ?: b ? c : d"));

        Assert.Equal(BinaryOperatorKind.Elvis, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
        Assert.Equal("c", Name(ternary.WhenTrue));
    }

    [Fact]
    public void SafeCall_InBranch_StaysASafeCall()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a?.b : d"));

        var member = Assert.IsType<MemberAccessExpression>(ternary.WhenTrue);
        Assert.True(member.IsSafeNavigation);
        Assert.Equal("a", Name(member.Target));
    }

    [Theory]
    // A lone '?' token starts a ternary however it is spaced.
    [InlineData("a?b:c")]
    [InlineData("a ? b : c")]
    [InlineData("a ?b : c")]
    [InlineData("a? b : c")]
    public void LoneQuestion_StartsATernary_HoweverItIsSpaced(string source)
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse(source));

        Assert.Equal("a", Name(ternary.Condition));
        Assert.Equal("b", Name(ternary.WhenTrue));
        Assert.Equal("c", Name(ternary.WhenFalse));
    }

    [Fact]
    public void BareReturn_IsAFirstBranch()
    {
        var statement = Assert.IsType<PropertyDeclaration>(Assert.Single(ParseBody("let r: Int = c ? return : 1")));

        var ternary = Assert.IsType<TernaryExpression>(statement.Initializer);
        Assert.Null(Assert.IsType<ReturnExpression>(ternary.WhenTrue).Value);
        Assert.IsType<LiteralExpression>(ternary.WhenFalse);
    }

    [Fact]
    public void QuestionDot_IsASafeCall()
    {
        var member = Assert.IsType<MemberAccessExpression>(Parse("a?.b"));

        Assert.True(member.IsSafeNavigation);
        Assert.Equal("a", Name(member.Target));
    }

    [Fact]
    public void QuestionColon_IsElvis()
    {
        var elvis = Assert.IsType<BinaryExpression>(Parse("a?:b"));

        Assert.Equal(BinaryOperatorKind.Elvis, elvis.Operator.Kind);
    }

    [Fact]
    public void QuestionBracket_IsASafeIndex()
    {
        var index = Assert.IsType<IndexExpression>(Parse("a?[i]"));

        Assert.True(index.IsSafeNavigation);
        Assert.Equal("a", Name(index.Target));
    }

    [Fact]
    public void SeparatedQuestionAndColon_AreATernaryMissingItsFirstBranch()
    {
        // '? :' is two tokens, not the '?:' token.
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("a ? : b")));

        var ternary = Assert.IsType<TernaryExpression>(parser.ParseExpression());

        Assert.IsType<ErrorExpression>(ternary.WhenTrue);
        Assert.Equal("b", Name(ternary.WhenFalse));
        Assert.Equal("SILK1017", Assert.Single(parser.Diagnostics).Descriptor.Id);
    }

    [Fact]
    public void BranchStartingWithABracket_IsNotASafeIndex()
    {
        // 'c ? [1] : [2]' lexes '?' then '[', so it is a ternary, not 'c?[1]'. List
        // literals are not parsed yet, so its branches are reported as missing.
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("c ? [1] : [2]")));

        var nodes = Descendants(parser.ParseExpression()).ToList();

        Assert.Contains(nodes, node => node is TernaryExpression);
        Assert.DoesNotContain(nodes, node => node is IndexExpression { IsSafeNavigation: true });
        var diagnostic = parser.Diagnostics.First();
        Assert.Equal("Expected an expression after '?' in a ternary", diagnostic.Message);
        Assert.Equal(new TextSpan(4, 1), diagnostic.Span);
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node)
        => node.Children.SelectMany(Descendants).Prepend(node);

    [Fact]
    public void NullableType_NextToATernaryInitializer()
    {
        var declaration = Assert.IsType<PropertyDeclaration>(Assert.Single(ParseBody("let x: Int? = c ? 1 : null")));

        Assert.IsType<NullableTypeSyntax>(declaration.Type);
        Assert.IsType<TernaryExpression>(declaration.Initializer);
    }

    [Fact]
    public void Ternary_InNamedArgument_NextToOtherNamedArguments()
    {
        var call = Assert.IsType<CallExpression>(Parse("F(a: c ? 1 : 2, b: d ? x : y)"));

        Assert.Equal(2, call.Arguments.Count);
        Assert.Equal("a", call.Arguments[0].Name?.Value);
        Assert.IsType<TernaryExpression>(call.Arguments[0].Expression);
        Assert.Equal("b", call.Arguments[1].Name?.Value);
        Assert.IsType<TernaryExpression>(call.Arguments[1].Expression);
    }

    [Fact]
    public void Ternary_InPositionalArgument_BeforeANamedArgument()
    {
        var call = Assert.IsType<CallExpression>(Parse("F(c ? x : y, b: 3)"));

        Assert.Null(call.Arguments[0].Name);
        var ternary = Assert.IsType<TernaryExpression>(call.Arguments[0].Expression);
        Assert.Equal("y", Name(ternary.WhenFalse));
        Assert.Equal("b", call.Arguments[1].Name?.Value);
    }

    [Fact]
    public void Ternary_InIfCondition_StopsAtTheBody()
    {
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(ParseBody("if c ? a : b { Print(1) }")));
        var ifExpression = Assert.IsType<IfExpression>(statement.Expression);

        Assert.IsType<TernaryExpression>(ifExpression.Condition);
        Assert.IsType<Block>(ifExpression.ThenBranch);
    }

    [Theory]
    [InlineData("x as Int?")]
    [InlineData("x as Int ?")]
    public void Cast_ToANullableType_TakesTheQuestion(string source)
    {
        var cast = Assert.IsType<AsExpression>(Parse(source));

        Assert.IsType<NullableTypeSyntax>(cast.Type);
    }

    [Fact]
    public void TypeCheck_AgainstANullableType_TakesTheQuestion()
    {
        var isExpression = Assert.IsType<IsExpression>(Parse("x is Int?"));

        Assert.IsType<NullableTypeSyntax>(isExpression.Type);
    }

    [Fact]
    public void QuestionColon_AfterACastType_IsElvisOverTheCast()
    {
        // 'x as Int?: 0' lexes '?:', so it is (x as Int) ?: 0.
        var elvis = Assert.IsType<BinaryExpression>(Parse("x as Int?: 0"));

        Assert.Equal(BinaryOperatorKind.Elvis, elvis.Operator.Kind);
        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<AsExpression>(elvis.Left).Type);
    }

    [Fact]
    public void QuestionDot_AfterACastType_IsASafeCallOnTheCast()
    {
        // 'x as Int?.ToString()' lexes '?.', so it is (x as Int)?.ToString().
        var call = Assert.IsType<CallExpression>(Parse("x as Int?.ToString()"));

        var member = Assert.IsType<MemberAccessExpression>(call.Callee);
        Assert.True(member.IsSafeNavigation);
        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<AsExpression>(member.Target).Type);
    }

    [Fact]
    public void QuestionBracket_AfterACastType_IsASafeIndexOnTheCast()
    {
        var index = Assert.IsType<IndexExpression>(Parse("x as Int?[0]"));

        Assert.True(index.IsSafeNavigation);
        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<AsExpression>(index.Target).Type);
    }

    [Fact]
    public void Elvis_AfterANullableCast_AppliesToTheCast()
    {
        // x as Int? ?: y is (x as Int?) ?: y
        var elvis = Assert.IsType<BinaryExpression>(Parse("x as Int? ?: y"));

        Assert.Equal(BinaryOperatorKind.Elvis, elvis.Operator.Kind);
        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(elvis.Left).Type);
    }

    [Fact]
    public void NullableCast_ThenATernaryQuestion_IsATernary()
    {
        // x as Int? ? a : b: the first '?' is the type's, the second the ternary's
        var ternary = Assert.IsType<TernaryExpression>(Parse("x as Int? ? a : b"));

        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(ternary.Condition).Type);
    }

    [Fact]
    public void ParenthesizedCast_IsATernaryCondition()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("(x as Int) ? a : b"));

        var cast = Assert.IsType<AsExpression>(Assert.IsType<ParenthesizedExpression>(ternary.Condition).Expression);
        Assert.IsType<SimpleTypeSyntax>(cast.Type);
    }

    [Fact]
    public void NullableCast_InATernaryBranch_IsNotReported()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? x as Int? : y"));

        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(ternary.WhenTrue).Type);
    }

    [Theory]
    // A '?' after the type of 'is' or 'as' makes it nullable, so ternary branches after
    // it are reported once, suggesting parentheses, and parsed as the ternary.
    [InlineData("func F() = x as Int ? a : b", "as", 20)]
    [InlineData("func F() = x as? Int ? a : b", "as?", 21)]
    [InlineData("func F() = x is Int ? a : b", "is", 20)]
    [InlineData("func F() = x !is Int ? a : b", "!is", 21)]
    [InlineData("func F() = x as Int? a : b", "as", 19)]
    [InlineData("func F() = x is Int ? -a : b", "is", 20)]
    [InlineData("func F() = x is Int ? (a) : b", "is", 20)]
    [InlineData("func F() = x is Int ? !a : b", "is", 20)]
    [InlineData("func F() = x is Int ? +a : b", "is", 20)]
    [InlineData("func F() = x is Int ? { a } : { b }", "is", 20)]
    [InlineData("func F() = x is Int ? a\n    : b", "is", 20)]
    [InlineData("func F() = x is Int ?\n    a : b", "is", 20)]
    [InlineData("func F() = x is Int\n    ? a : b", "is", 24)]
    [InlineData("func F(x: Int, c: Bool): Int = x is Int ? c ? a : 2 : b", "is", 40)]
    [InlineData("func F(x: Int, c: Bool): String = x is Int ? \"${c ? a : 2}\" : b", "is", 43)]
    [InlineData("func F(x: Int): Int = x is Int ? try { a } catch e: Exception { 0 } : b", "is", 31)]
    public void TernaryBranches_AfterAnOperandType_SuggestParentheses(string source, string operatorText, int start)
    {
        var (unit, diagnostics) = ParseUnit(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SILK1018", diagnostic.Descriptor.Id);
        Assert.Equal(
            $"A '?' after the type in '{operatorText}' makes the type nullable; to use the '{operatorText}' expression as a ternary condition, put it in parentheses",
            diagnostic.Message);
        Assert.Equal(new TextSpan(start, 1), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var ternary = Assert.IsType<TernaryExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        Assert.Contains(Descendants(ternary.WhenTrue), node => node is IdentifierExpression { Name: "a" });
        Assert.Contains(Descendants(ternary.WhenFalse), node => node is IdentifierExpression { Name: "b" });
    }

    [Theory]
    // Each '?' of a chain or nesting of unparenthesized is/as conditions is reported
    // once, with nothing else.
    [InlineData("func F() = o is Int ? 1 : o is Int ? 2 : 3", 2)]
    [InlineData("func F() = o is Int ? o is Int ? 1 : 2 : 3", 2)]
    [InlineData("func F() = c ? x is Int ? 1 : 2 : 3", 1)]
    [InlineData("func F() = o is Int ? -1 : o is Int ? -2 : 3", 2)]
    [InlineData("func F() = c ? x is Int ? -1 : 2 : 3", 1)]
    [InlineData("func F() = c ? x is Int ? (1) : 2 : 3", 1)]
    [InlineData("func F() = c ? x is Int\n    ? -1 : 2 : 3", 1)]
    [InlineData("func F() = a ? b ? x is Int ? -1 : 2 : 3 : 4", 1)]
    public void TernaryChains_OnOperandTypes_ReportEachQuestionOnce(string source, int count)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.Equal(count, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal("SILK1018", d.Descriptor.Id));
    }

    [Theory]
    // Deep nesting stays fast: nullable operands in first branches, and a long chain of
    // speculated hints, where each operand's speculation is remembered.
    [InlineData("c ? x is Int? : ", "false", 0)]
    [InlineData("o is Int ? -1 : ", "0", 200)]
    public void DeeplyNestedOperandTypes_ParseQuickly(string level, string last, int hints)
    {
        const int depth = 200;
        var source = "func F() = " + string.Concat(Enumerable.Repeat(level, depth)) + last;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var (_, diagnostics) = ParseUnit(source);

        Assert.Equal(hints, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal("SILK1018", d.Descriptor.Id));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Parsing took {stopwatch.Elapsed}.");
    }

    [Theory]
    // A broken ternary on an is/as result gets the hint, then the ternary's own error.
    [InlineData("func F() = c ? o is Int ? 1 : 2", "SILK1012")]
    [InlineData("func F() = o as Int ? 1 2", "SILK1012")]
    public void BrokenTernary_OnAnOperandType_GetsTheHintThenItsOwnError(string source, string secondId)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.Equal(["SILK1018", secondId], diagnostics.Select(d => d.Descriptor.Id));
    }

    [Theory]
    // A nullable type operand followed by what may validly come next is not reported.
    [InlineData("func F() {\n    let y = x as Int?\n    G()\n    let z: Int = 1\n}")]
    [InlineData("func F() {\n    let y = x as Int?\n    let z: Int = 1\n}")]
    [InlineData("func F() {\n    let y = x is Int?\n    for i: Int in 1...2 { }\n}")]
    [InlineData("func F() {\n    let y = x is Int?\n    outer@ for i: Int in 1...2 { }\n}")]
    [InlineData("func F() {\n    let y = x is Int?\n    try { G() } catch e: Exception { H() }\n}")]
    [InlineData("func F() {\n    let y = x as Int?\n    c ? a : b ? d : e\n}")]
    [InlineData("func F() {\n    let y = x as Int?\n    ? a : b\n}")]
    [InlineData("func F() = G(c ? o as String? + \"!\" : \"none\")")]
    [InlineData("func F() = c ? x as Int? - 1 : 0")]
    [InlineData("func F() = c ? a ? b : x as Int? - 1 : 0")]
    [InlineData("func F() = a ? b ? x as Int? - 1 : 0 : 2")]
    [InlineData("func F() { let y = c ? return o as String? + \"!\" : \"none\" }")]
    [InlineData("func F(x: Int, c: Bool): Int = c ? throw x as Int? - 1 : 0")]
    [InlineData("func F() { x as Int? += 1 }")]
    [InlineData("func F() { while x is Int? { G() } }")]
    [InlineData("func F() { c ? do { G() } while o as String? + \"!\" == \"x\" : G() }")]
    [InlineData("func F() { c ? l@ do { G() } while o as String? + \"!\" == \"x\" : G() }")]
    [InlineData("func F() = a ? b ? c ? x as Int? - 1 : 0 : 1 : 2")]
    [InlineData("func F() = x as Int? != null")]
    [InlineData("func F() = x as Int? !is Int")]
    [InlineData("func F() = x as Int?!!")]
    [InlineData("func F() = F(a: x as Int?, b: 1)")]
    [InlineData("func F() { when (x) { is Int? -> 1\n else -> 2 } }")]
    [InlineData("func F() { if x is Int? { G() } }")]
    public void NullableOperandType_FollowedByValidCode_IsNotReported(string source)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.DoesNotContain(diagnostics, d => d.Descriptor.Id == "SILK1018");
    }

    [Fact]
    public void Ternary_ContinuesAcrossLines_AfterTheQuestionAndBeforeTheColon()
    {
        var statements = ParseBody("let x = c ?\n    1\n    : 2");

        var declaration = Assert.IsType<PropertyDeclaration>(Assert.Single(statements));
        Assert.IsType<TernaryExpression>(declaration.Initializer);
    }

    [Fact]
    public void Ternary_ContinuesOntoALineStartingWithTheQuestion()
    {
        var statements = ParseBody("let x = c\n    ? 1\n    : 2\nPrint(x)");

        var declaration = Assert.IsType<PropertyDeclaration>(statements[0]);
        Assert.IsType<TernaryExpression>(declaration.Initializer);
        Assert.Equal(2, statements.Count);
    }

    [Theory]
    // A missing ':' is reported where it was expected.
    [InlineData("func F(c: Bool) = c ? 1", "SILK1012", "Expected ':' after the first branch of a ternary", 23, 0)]
    [InlineData("func F(c: Bool) = c ? 1 2", "SILK1012", "Expected ':' after the first branch of a ternary", 24, 1)]
    // A missing branch is reported where the branch should start.
    [InlineData("func F(c: Bool) = c ? : 2", "SILK1017", "Expected an expression after '?' in a ternary", 22, 1)]
    [InlineData("func F(c: Bool) = c ? 1 :", "SILK1017", "Expected an expression after ':' in a ternary", 25, 0)]
    [InlineData("func F(c: Bool) = c ? 1 : )", "SILK1017", "Expected an expression after ':' in a ternary", 26, 1)]
    public void Error_ReportsWordingAndSpan(string source, string expectedId, string expectedMessage, int start, int length)
    {
        var (_, diagnostics) = ParseUnit(source);

        var diagnostic = diagnostics.First();
        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
        Assert.Equal(new TextSpan(start, length), diagnostic.Span);
    }

    [Theory]
    [InlineData("func F(c: Bool) = c ? 1")]
    [InlineData("func F(c: Bool) = c ? : 2")]
    [InlineData("func F(c: Bool) = c ? 1 :")]
    [InlineData("func F(c: Bool) = c ? 1 2")]
    [InlineData("func F(c: Bool) = c ?")]
    public void Error_IsReportedOnce(string source)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.Single(diagnostics);
    }
}
