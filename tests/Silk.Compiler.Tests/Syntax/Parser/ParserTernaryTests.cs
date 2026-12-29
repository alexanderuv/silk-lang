using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;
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

    private static IReadOnlyList<Statement> ParseBody(string body)
    {
        var block = ParseBlock(body, out var diagnostics);
        Assert.Empty(diagnostics);
        return block.Statements;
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
        var assignment = Assert.IsType<AssignmentStatement>(Assert.Single(ParseBody("x = c ? a : b")));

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
    public void NullCoalescing_InBranches_BindsTighter_Than_Ternary()
    {
        // c ? a ?? b : d ?? e parses as c ? (a ?? b) : (d ?? e)
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a ?? b : d ?? e"));

        Assert.Equal(BinaryOperatorKind.NullCoalescing, Assert.IsType<BinaryExpression>(ternary.WhenTrue).Operator.Kind);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, Assert.IsType<BinaryExpression>(ternary.WhenFalse).Operator.Kind);
    }

    [Fact]
    public void NullCoalescing_InCondition_BindsTighter_Than_Ternary()
    {
        // a ?? b ? c : d parses as (a ?? b) ? c : d
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ?? b ? c : d"));

        Assert.Equal(BinaryOperatorKind.NullCoalescing, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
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
        var statement = Assert.IsType<LocalDeclarationStatement>(Assert.Single(ParseBody("let r: Int = c ? return : 1")));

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
    public void QuestionQuestion_IsNullCoalescing()
    {
        var coalescing = Assert.IsType<BinaryExpression>(Parse("a??b"));

        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
    }

    [Fact]
    public void QuestionBracket_IsASafeIndex()
    {
        var index = Assert.IsType<IndexExpression>(Parse("a?[i]"));

        Assert.True(index.IsSafeNavigation);
        Assert.Equal("a", Name(index.Target));
    }

    [Theory]
    // '?:' is no operator: a '?' followed by a ':' is a ternary, however it is spaced.
    [InlineData("a ? : b", 4)]
    [InlineData("a ?: b", 3)]
    [InlineData("a?:b", 2)]
    public void QuestionThenColon_IsATernaryMissingItsFirstBranch(string source, int colon)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var error = Assert.IsType<ErrorExpression>(parser.ParseExpression());

        var diagnostic = Assert.Single(parser.Diagnostics);
        Assert.Equal("SILK1017", diagnostic.Descriptor.Id);
        Assert.Equal("Expected an expression after '?' in a ternary, got ':'", diagnostic.Message);
        Assert.Equal(new TextSpan(colon, 1), diagnostic.Span);
        Assert.Equal(TextSpan.FromBounds(0, source.IndexOf('?', StringComparison.Ordinal) + 1), error.Span);
    }

    [Fact]
    public void BranchStartingWithABracket_IsNotASafeIndex()
    {
        // 'c ? [1] : [2]' lexes '?' then '[', so it is a ternary, not 'c?[1]'. List
        // literals are not parsed yet, so its first branch is reported as missing.
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("c ? [1] : [2]")));

        Assert.IsType<ErrorExpression>(parser.ParseExpression());

        var diagnostic = Assert.Single(parser.Diagnostics);
        Assert.Equal("Expected an expression after '?' in a ternary, got '['", diagnostic.Message);
        Assert.Equal(new TextSpan(4, 1), diagnostic.Span);
    }

    [Fact]
    public void NullableType_NextToATernaryInitializer()
    {
        var declaration = Assert.IsType<LocalDeclarationStatement>(Assert.Single(ParseBody("let x: Int? = c ? 1 : null")));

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
    // The nullable '?' is written against its type.
    [InlineData("x as Int?")]
    [InlineData("x as? Int?")]
    public void Cast_ToANullableType_TakesTheQuestion(string source)
    {
        var cast = Assert.IsType<AsExpression>(Parse(source));

        Assert.IsType<NullableTypeSyntax>(cast.Type);
    }

    [Theory]
    // A '?' with whitespace before it, after the type of 'as', 'as?' or 'is', starts a
    // ternary on the whole expression; no parentheses are needed.
    [InlineData("x as Int ? a : b")]
    [InlineData("x as? Int ? a : b")]
    [InlineData("x is Int ? a : b")]
    [InlineData("x !is Int ? a : b")]
    [InlineData("x is Int ?a : b")]
    [InlineData("x is Int\n    ? a : b")]
    [InlineData("x is Int/*c*/? a : b")]
    [InlineData("x as Int /*c*/? a : b")]
    public void SpacedQuestion_AfterAnOperandType_StartsATernary(string source)
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse(source));

        var type = ternary.Condition switch
        {
            AsExpression cast => cast.Type,
            IsExpression check => check.Type,
            var other => throw new Xunit.Sdk.XunitException($"Unexpected condition {other}"),
        };
        Assert.IsType<SimpleTypeSyntax>(type);
        Assert.Equal("a", Name(ternary.WhenTrue));
        Assert.Equal("b", Name(ternary.WhenFalse));
    }

    [Fact]
    public void TypeCheck_WithASpacedQuestion_IsATernaryWithANegativeBranch()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("x is Int ? -1 : 2"));

        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<IsExpression>(ternary.Condition).Type);
        Assert.IsType<UnaryExpression>(ternary.WhenTrue);
    }

    [Fact]
    public void TypeCheck_AgainstANullableType_TakesTheQuestion()
    {
        var isExpression = Assert.IsType<IsExpression>(Parse("x is Int?"));

        Assert.IsType<NullableTypeSyntax>(isExpression.Type);
    }

    [Fact]
    public void QuestionQuestion_AfterACastType_IsNullCoalescingOverTheCast()
    {
        // 'x as Int?? 0' lexes '??', so it is (x as Int) ?? 0.
        var coalescing = Assert.IsType<BinaryExpression>(Parse("x as Int?? 0"));

        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<AsExpression>(coalescing.Left).Type);
    }

    [Theory]
    [InlineData("c ? x as Int?: y")]
    [InlineData("c ? x as Int?:y")]
    public void QuestionThenColon_AfterACastTypeInABranch_IsTheNullableMarkerAndTheTernarysColon(string source)
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse(source));

        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(ternary.WhenTrue).Type);
        Assert.Equal("y", Name(ternary.WhenFalse));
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
    public void NullCoalescing_AfterANullableCast_AppliesToTheCast()
    {
        // x as Int? ?? y is (x as Int?) ?? y
        var coalescing = Assert.IsType<BinaryExpression>(Parse("x as Int? ?? y"));

        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(coalescing.Left).Type);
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
    // Chains and nestings of is/as conditions with a spaced '?' parse cleanly.
    [InlineData("func F() = o is Int ? 1 : o is Int ? 2 : 3")]
    [InlineData("func F() = o is Int ? o is Int ? 1 : 2 : 3")]
    [InlineData("func F() = c ? x is Int ? 1 : 2 : 3")]
    [InlineData("func F() = o is Int ? -1 : o is Int ? -2 : 3")]
    [InlineData("func F() = c ? x is Int\n    ? -1 : 2 : 3")]
    [InlineData("func F() = x is Int ? { a } : { b }")]
    [InlineData("func F(x: Int): Int = x is Int ? try { a } catch e: Exception { 0 } : b")]
    public void TernaryChains_OnOperandTypes_ParseCleanly(string source)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    // 'as?' is written with the '?' against 'as'; a separated '?' is not a type.
    [InlineData("func F() = x as ? Int", 16)]
    [InlineData("func F() = x as/*c*/? Int", 20)]
    public void SeparatedQuestion_AfterAs_IsNotASafeCast(string source, int start)
    {
        var (_, diagnostics) = ParseUnit(source);

        var only = Assert.Single(diagnostics);
        Assert.Equal("SILK1003", only.Descriptor.Id);
        Assert.Equal("Expected type, got '?'", only.Message);
        Assert.Equal(new TextSpan(start, 1), only.Span);
    }

    [Fact]
    public void AttachedQuestion_BeforeTernaryBranches_GetsTheOrdinaryParseError()
    {
        // 'x as Int? a : b': the '?' against 'Int' makes it nullable, so the function
        // ends there and 'a : b' is a run of tokens that starts no declaration.
        var (_, diagnostics) = ParseUnit("func F() = x as Int? a : b");

        var only = Assert.Single(diagnostics);
        Assert.Equal("SILK1001", only.Descriptor.Id);
        Assert.Equal("Expected declaration, got 'a'", only.Message);
        Assert.Equal(new TextSpan(21, 5), only.Span);
    }

    [Theory]
    // A nullable type operand followed by what may validly come next parses cleanly.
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
    [InlineData("func F() { do { G() } while o as String? + \"!\" == \"x\" }")]
    [InlineData("func F() { l@ do { G() } while o as String? + \"!\" == \"x\" }")]
    [InlineData("func F() = a ? b ? c ? x as Int? - 1 : 0 : 1 : 2")]
    [InlineData("func F() = x as Int? != null")]
    [InlineData("func F() = x as Int? !is Int")]
    [InlineData("func F() = x as Int?!!")]
    [InlineData("func F() = F(a: x as Int?, b: 1)")]
    [InlineData("func F() { if x is Int? { G() } }")]
    public void NullableOperandType_FollowedByValidCode_ParsesCleanly(string source)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Ternary_ContinuesAcrossLines_AfterTheQuestionAndBeforeTheColon()
    {
        var statements = ParseBody("let x = c ?\n    1\n    : 2");

        var declaration = Assert.IsType<LocalDeclarationStatement>(Assert.Single(statements));
        Assert.IsType<TernaryExpression>(declaration.Initializer);
    }

    [Fact]
    public void Ternary_ContinuesOntoALineStartingWithTheQuestion()
    {
        var statements = ParseBody("let x = c\n    ? 1\n    : 2\nPrint(x)");

        var declaration = Assert.IsType<LocalDeclarationStatement>(statements[0]);
        Assert.IsType<TernaryExpression>(declaration.Initializer);
        Assert.Equal(2, statements.Count);
    }

    [Theory]
    // A missing ':' is reported where it was expected.
    [InlineData("func F(c: Bool) = c ? 1", "SILK1012", "Expected ':' after the first branch of a ternary, got end of file", 23, 0)]
    [InlineData("func F(c: Bool) = c ? 1 2", "SILK1012", "Expected ':' after the first branch of a ternary, got '2'", 24, 1)]
    // A missing branch is reported where the branch should start.
    [InlineData("func F(c: Bool) = c ? : 2", "SILK1017", "Expected an expression after '?' in a ternary, got ':'", 22, 1)]
    [InlineData("func F(c: Bool) = c ? 1 :", "SILK1017", "Expected an expression after ':' in a ternary, got end of file", 25, 0)]
    [InlineData("func F(c: Bool) = c ? 1 : )", "SILK1017", "Expected an expression after ':' in a ternary, got ')'", 26, 1)]
    public void Error_ReportsWordingAndSpan(string source, string expectedId, string expectedMessage, int start, int length)
    {
        var (_, diagnostics) = ParseUnit(source);

        var diagnostic = Assert.Single(diagnostics);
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
