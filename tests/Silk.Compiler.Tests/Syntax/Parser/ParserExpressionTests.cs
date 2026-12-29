using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for expression parsing.
/// </summary>
public sealed class ParserExpressionTests
{
    private static Expression Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    #region Literal Expressions

    [Fact]
    public void Parse_IntegerLiteral()
    {
        var expr = Parse("42");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.Integer, literal.Kind);
        Assert.Equal(42, literal.Value);
    }

    [Fact]
    public void Parse_LongLiteral()
    {
        var expr = Parse("42L");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.Long, literal.Kind);
        Assert.Equal(42L, literal.Value);
    }

    [Fact]
    public void Parse_FloatLiteral()
    {
        var expr = Parse("3.14f");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.Float, literal.Kind);
        Assert.Equal(3.14f, literal.Value);
    }

    [Fact]
    public void Parse_DoubleLiteral()
    {
        var expr = Parse("3.14");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.Double, literal.Kind);
        Assert.Equal(3.14, literal.Value);
    }

    [Fact]
    public void Parse_CharacterLiteral()
    {
        var expr = Parse("'a'");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.Character, literal.Kind);
        Assert.Equal('a', literal.Value);
    }

    [Fact]
    public void Parse_StringLiteral()
    {
        var expr = Parse("\"hello\"");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.String, literal.Kind);
        Assert.Equal("hello", literal.Value);
    }

    [Fact]
    public void Parse_StringLiteral_SpanIncludesQuotes()
    {
        var expr = Parse("  \"hello\"");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(new TextSpan(2, 7), literal.Span);
    }

    [Fact]
    public void Parse_EmptyStringLiteral_SpanIncludesBothQuotes()
    {
        var expr = Parse("\"\"");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal("", literal.Value);
        Assert.Equal(new TextSpan(0, 2), literal.Span);
    }

    [Fact]
    public void Parse_TrueLiteral()
    {
        var expr = Parse("true");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.True, literal.Kind);
        Assert.Equal(true, literal.Value);
    }

    [Fact]
    public void Parse_FalseLiteral()
    {
        var expr = Parse("false");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.False, literal.Kind);
        Assert.Equal(false, literal.Value);
    }

    [Fact]
    public void Parse_NullLiteral()
    {
        var expr = Parse("null");
        var literal = Assert.IsType<LiteralExpression>(expr);
        Assert.Equal(LiteralKind.Null, literal.Kind);
        Assert.Null(literal.Value);
    }

    #endregion

    #region Binary Expressions

    [Fact]
    public void Parse_Addition()
    {
        var expr = Parse("1 + 2");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Add, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_Subtraction()
    {
        var expr = Parse("1 - 2");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Subtract, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_Multiplication()
    {
        var expr = Parse("1 * 2");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Multiply, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_Division()
    {
        var expr = Parse("1 / 2");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Divide, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_Modulo()
    {
        var expr = Parse("1 % 2");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Modulo, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_Equals()
    {
        var expr = Parse("a == b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Equals, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_NotEquals()
    {
        var expr = Parse("a != b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.NotEquals, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_LessThan()
    {
        var expr = Parse("a < b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.LessThan, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_LessThanOrEqual()
    {
        var expr = Parse("a <= b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.LessThanOrEqual, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_GreaterThan()
    {
        var expr = Parse("a > b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.GreaterThan, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_GreaterThanOrEqual()
    {
        var expr = Parse("a >= b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.GreaterThanOrEqual, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_LogicalAnd()
    {
        var expr = Parse("a && b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.And, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_LogicalOr()
    {
        var expr = Parse("a || b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Or, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_ReferenceEquals()
    {
        var expr = Parse("a === b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.ReferenceEquals, binary.Operator.Kind);
    }

    [Fact]
    public void Parse_ReferenceNotEquals()
    {
        var expr = Parse("a !== b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.ReferenceNotEquals, binary.Operator.Kind);
    }

    #endregion

    #region Unary Expressions

    [Fact]
    public void Parse_UnaryPlus()
    {
        var expr = Parse("+x");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.Plus, unary.Kind);
        Assert.True(unary.IsPrefix);
    }

    [Fact]
    public void Parse_UnaryMinus()
    {
        var expr = Parse("-x");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.Minus, unary.Kind);
        Assert.True(unary.IsPrefix);
    }

    [Fact]
    public void Parse_LogicalNot()
    {
        var expr = Parse("!x");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.Not, unary.Kind);
        Assert.True(unary.IsPrefix);
    }

    [Fact]
    public void Parse_PrefixIncrement()
    {
        var expr = Parse("++x");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.PrefixIncrement, unary.Kind);
        Assert.True(unary.IsPrefix);
    }

    [Fact]
    public void Parse_PrefixDecrement()
    {
        var expr = Parse("--x");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.PrefixDecrement, unary.Kind);
        Assert.True(unary.IsPrefix);
    }

    [Fact]
    public void Parse_PostfixIncrement()
    {
        var expr = Parse("x++");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.PostfixIncrement, unary.Kind);
        Assert.True(unary.IsPostfix);
    }

    [Fact]
    public void Parse_PostfixDecrement()
    {
        var expr = Parse("x--");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.PostfixDecrement, unary.Kind);
        Assert.True(unary.IsPostfix);
    }

    [Fact]
    public void Parse_NotNullAssertion()
    {
        var expr = Parse("x!!");
        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.NotNull, unary.Kind);
        Assert.True(unary.IsPostfix);
    }

    [Fact]
    public void Parse_NotNullAssertionThenMemberAccess()
    {
        // a!!.b should parse as (a!!).b
        var expr = Parse("a!!.b");
        var member = Assert.IsType<MemberAccessExpression>(expr);
        Assert.Equal("b", member.MemberName.Value);
        var unary = Assert.IsType<UnaryExpression>(member.Target);
        Assert.Equal(UnaryOperatorKind.NotNull, unary.Kind);
    }

    #endregion

    #region Parenthesized Expressions

    [Fact]
    public void Parse_ParenthesizedExpression()
    {
        var expr = Parse("(42)");
        var paren = Assert.IsType<ParenthesizedExpression>(expr);
        var literal = Assert.IsType<LiteralExpression>(paren.Expression);
        Assert.Equal(42, literal.Value);
    }

    [Fact]
    public void Parse_NestedParentheses()
    {
        var expr = Parse("((1 + 2))");
        var outer = Assert.IsType<ParenthesizedExpression>(expr);
        var inner = Assert.IsType<ParenthesizedExpression>(outer.Expression);
        var binary = Assert.IsType<BinaryExpression>(inner.Expression);
    }

    #endregion

    #region Safe Navigation

    [Fact]
    public void Parse_SafeMemberAccess()
    {
        var expr = Parse("a?.b");
        var member = Assert.IsType<MemberAccessExpression>(expr);
        Assert.True(member.IsSafeNavigation);
        Assert.Equal("b", member.Name);
    }

    [Fact]
    public void Parse_ChainedSafeNavigation()
    {
        var expr = Parse("a?.b?.c");
        var outer = Assert.IsType<MemberAccessExpression>(expr);
        Assert.True(outer.IsSafeNavigation);
        Assert.Equal("c", outer.Name);

        var inner = Assert.IsType<MemberAccessExpression>(outer.Target);
        Assert.True(inner.IsSafeNavigation);
        Assert.Equal("b", inner.Name);
    }

    #endregion

    #region Assignment Statements
    // Note: Assignments are statements in Silk, not expressions.
    // They can only appear in statement context (inside blocks/functions).

    private static AssignmentStatement ParseAssignmentInBlock(string assignment)
        => Assert.IsType<AssignmentStatement>(ParseStatement(assignment));

    [Fact]
    public void Parse_SimpleAssignment()
    {
        var assignment = ParseAssignmentInBlock("x = 42");
        Assert.Equal(AssignmentOperatorKind.Assign, assignment.Kind);
    }

    [Theory]
    [InlineData("a?.b = c")]
    [InlineData("a?.b?.c += d")]
    [InlineData("a?[0] = c")]
    [InlineData("a\n    ?.b\n    ?.c = d")]
    public void Parse_AssignmentToASafeCall_HasItAsTheTarget(string source)
        => Assert.True(ParseAssignmentInBlock(source).Target is MemberAccessExpression { IsSafeNavigation: true } or IndexExpression { IsSafeNavigation: true });

    [Fact]
    public void Parse_AddAssignment()
    {
        var assignment = ParseAssignmentInBlock("x += 1");
        Assert.Equal(AssignmentOperatorKind.AddAssign, assignment.Kind);
    }

    [Fact]
    public void Parse_SubtractAssignment()
    {
        var assignment = ParseAssignmentInBlock("x -= 1");
        Assert.Equal(AssignmentOperatorKind.SubtractAssign, assignment.Kind);
    }

    [Fact]
    public void Parse_MultiplyAssignment()
    {
        var assignment = ParseAssignmentInBlock("x *= 2");
        Assert.Equal(AssignmentOperatorKind.MultiplyAssign, assignment.Kind);
    }

    [Fact]
    public void Parse_DivideAssignment()
    {
        var assignment = ParseAssignmentInBlock("x /= 2");
        Assert.Equal(AssignmentOperatorKind.DivideAssign, assignment.Kind);
    }

    [Fact]
    public void Parse_ModuloAssignment()
    {
        var assignment = ParseAssignmentInBlock("x %= 2");
        Assert.Equal(AssignmentOperatorKind.ModuloAssign, assignment.Kind);
    }

    #endregion

    #region Range Expressions

    [Fact]
    public void Parse_InclusiveRange()
    {
        var expr = Parse("1...10");
        var range = Assert.IsType<RangeExpression>(expr);
        Assert.True(range.IsInclusive);
        Assert.False(range.IsExclusive);
    }

    [Fact]
    public void Parse_ExclusiveRange()
    {
        var expr = Parse("0..<n");
        var range = Assert.IsType<RangeExpression>(expr);
        Assert.True(range.IsExclusive);
        Assert.False(range.IsInclusive);
    }

    #endregion

    #region Type Check Expressions

    [Fact]
    public void Parse_IsExpression()
    {
        var expr = Parse("x is Int");
        var isExpr = Assert.IsType<IsExpression>(expr);
        Assert.False(isExpr.IsNegated);
    }

    [Fact]
    public void Parse_NotIsExpression()
    {
        var expr = Parse("x !is Int");
        var isExpr = Assert.IsType<IsExpression>(expr);
        Assert.True(isExpr.IsNegated);
    }

    [Fact]
    public void Parse_AsExpression()
    {
        var expr = Parse("x as Int");
        var asExpr = Assert.IsType<AsExpression>(expr);
        Assert.False(asExpr.IsSafe);
    }

    [Fact]
    public void Parse_SafeAsExpression()
    {
        var expr = Parse("x as? Int");
        var asExpr = Assert.IsType<AsExpression>(expr);
        Assert.True(asExpr.IsSafe);
    }

    #endregion

    #region Containment Expressions

    [Fact]
    public void Parse_InExpression()
    {
        var expr = Parse("x in list");
        var inExpr = Assert.IsType<InExpression>(expr);
        Assert.False(inExpr.IsNegated);
    }

    [Fact]
    public void Parse_NotInExpression()
    {
        var expr = Parse("x !in list");
        var inExpr = Assert.IsType<InExpression>(expr);
        Assert.True(inExpr.IsNegated);
    }

    #endregion

    #region Null Coalescing Operator

    [Fact]
    public void Parse_NullCoalescingOperator()
    {
        var expr = Parse("a ?? b");
        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, binary.Operator.Kind);
    }

    #endregion

    #region Call Expressions

    [Fact]
    public void Parse_SimpleCall()
    {
        var expr = Parse("foo()");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.Empty(call.Arguments);
    }

    [Fact]
    public void Parse_CallWithArguments()
    {
        var expr = Parse("foo(1, 2, 3)");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.Equal(3, call.Arguments.Count);
    }

    [Fact]
    public void Parse_CallWithNamedArguments()
    {
        var expr = Parse("foo(name: \"John\", age: 25)");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.Equal(2, call.Arguments.Count);
        Assert.Equal("name", call.Arguments[0].Name?.Value);
        Assert.Equal("age", call.Arguments[1].Name?.Value);
    }

    #endregion

    #region Index Expressions

    [Fact]
    public void Parse_IndexExpression()
    {
        var expr = Parse("a[0]");
        var index = Assert.IsType<IndexExpression>(expr);
        Assert.Equal(1, index.Arguments.Count);
    }

    [Fact]
    public void Parse_MultiDimensionalIndex()
    {
        var expr = Parse("a[i, j]");
        var index = Assert.IsType<IndexExpression>(expr);
        Assert.Equal(2, index.Arguments.Count);
    }

    [Fact]
    public void Parse_SafeIndexExpression()
    {
        var expr = Parse("a?[0]");
        var index = Assert.IsType<IndexExpression>(expr);
        Assert.True(index.IsSafeNavigation);
    }

    [Fact]
    public void Parse_IndexThenMemberAccess()
    {
        // arr[0].field should parse as (arr[0]).field
        // Note: 'field' is a keyword in Silk, but keywords are valid as member names
        var expr = Parse("arr[0].field");
        var member = Assert.IsType<MemberAccessExpression>(expr);
        Assert.Equal(TokenKind.FieldKeyword, member.MemberName.Kind);
        var index = Assert.IsType<IndexExpression>(member.Target);
        Assert.IsType<IdentifierExpression>(index.Target);
    }

    #endregion

    #region Member Access

    [Fact]
    public void Parse_MemberAccess()
    {
        var expr = Parse("a.b");
        var member = Assert.IsType<MemberAccessExpression>(expr);
        Assert.Equal("b", member.Name);
        Assert.False(member.IsSafeNavigation);
    }

    public static TheoryData<string> Keywords =>
    [
        .. Enum.GetValues<TokenKind>()
            .Where(kind => kind.ToString().EndsWith("Keyword", StringComparison.Ordinal))
            .Select(kind => TokenSpelling.Of(kind).Trim('\'')),
    ];

    [Theory]
    [MemberData(nameof(Keywords))]
    public void Parse_KeywordAfterDot_IsAMemberName(string keyword)
    {
        Assert.Equal(keyword, Assert.IsType<MemberAccessExpression>(Parse($"a.{keyword}")).Name);
        Assert.Equal(keyword, Assert.IsType<MemberAccessExpression>(Parse($"a?.{keyword}")).Name);

        var component = Assert.Single(Assert.IsType<KeyPathExpression>(Parse($"\\T.{keyword}")).Components);
        Assert.Equal(keyword, component.Member.Value);
    }

    public static TheoryData<string> HardKeywords =>
    [
        .. Enum.GetValues<TokenKind>()
            .Where(Silk.Compiler.Syntax.Parser.IsHardKeyword)
            .Select(kind => TokenSpelling.Of(kind).Trim('\'')),
    ];

    [Theory]
    [MemberData(nameof(HardKeywords))]
    public void Parse_HardKeywordOnTheLineAfterADot_IsNoMemberName(string keyword)
    {
        AssertError($"a.\n{keyword}", $"SILK1007: Expected member name, got '{keyword}'");
        AssertError($"a?. // comment\n{keyword}", $"SILK1007: Expected member name, got '{keyword}'");
        AssertError($"\\T.\n{keyword}", $"SILK1009: Expected member name after '.' in key path, got '{keyword}'");

        void AssertError(string source, string expected)
        {
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
            parser.ParseExpression();

            var only = Assert.Single(parser.Diagnostics);
            Assert.Equal(expected, $"{only.Descriptor.Id}: {only.Message}");
            Assert.Equal(new TextSpan(source.Length - keyword.Length, keyword.Length), only.Span);
        }
    }

    [Theory]
    [InlineData("b", "b")]
    [InlineData("`class`", "class")]
    [InlineData("by", "by")]
    [InlineData("infix", "infix")]
    [InlineData("extension", "extension")]
    public void Parse_IdentifierOnTheLineAfterADot_IsAMemberName(string written, string name)
    {
        Assert.Equal(name, Assert.IsType<MemberAccessExpression>(Parse($"a.\n{written}")).Name);
        Assert.Equal(name, Assert.IsType<MemberAccessExpression>(Parse($"a?.\n\n{written}")).Name);

        var component = Assert.Single(Assert.IsType<KeyPathExpression>(Parse($"\\T.\n{written}")).Components);
        Assert.Equal(name, component.Member.Value);
    }

    [Theory]
    [MemberData(nameof(HardKeywords))]
    public void Parse_KeywordAfterADotThatStartsALine_IsAMemberName(string keyword)
        => Assert.Equal(keyword, Assert.IsType<MemberAccessExpression>(Parse($"a\n.{keyword}")).Name);

    [Fact]
    public void Parse_ChainedMemberAccess()
    {
        var expr = Parse("a.b.c");
        var outer = Assert.IsType<MemberAccessExpression>(expr);
        Assert.Equal("c", outer.Name);

        var inner = Assert.IsType<MemberAccessExpression>(outer.Target);
        Assert.Equal("b", inner.Name);
    }

    #endregion

    #region T160: Lambda Expression Tests

    [Fact]
    public void Parse_SimpleLambdaWithArrow()
    {
        var expr = Parse("{ x -> x + 1 }");
        var lambda = Assert.IsType<LambdaExpression>(expr);
        Assert.Single(lambda.Parameters);
        Assert.Equal("x", lambda.Parameters[0].Name.Value?.ToString());
    }

    [Fact]
    public void Parse_LambdaWithMultipleParameters()
    {
        var expr = Parse("{ x, y -> x + y }");
        var lambda = Assert.IsType<LambdaExpression>(expr);
        Assert.Equal(2, lambda.Parameters.Count);
    }

    [Fact]
    public void Parse_LambdaWithTypedParameters()
    {
        var expr = Parse("{ x: Int -> x + 1 }");
        var lambda = Assert.IsType<LambdaExpression>(expr);
        Assert.Single(lambda.Parameters);
        Assert.NotNull(lambda.Parameters[0].Type);
    }

    [Fact]
    public void Parse_LambdaWithMultipleTypedParameters()
    {
        var expr = Parse("{ x: Int, y: Int -> x + y }");
        var lambda = Assert.IsType<LambdaExpression>(expr);
        Assert.Equal(2, lambda.Parameters.Count);
        Assert.NotNull(lambda.Parameters[0].Type);
        Assert.NotNull(lambda.Parameters[1].Type);
    }

    [Fact]
    public void Parse_LambdaWithBlockBody()
    {
        var expr = Parse("{ x -> let y = x * 2; y }");
        var lambda = Assert.IsType<LambdaExpression>(expr);
        Assert.Equal(2, lambda.Statements.Length);
    }

    [Fact]
    public void Parse_LambdaImplicitParameter()
    {
        // Lambda without explicit parameters uses implicit 'it'
        var expr = Parse("{ it + 1 }");
        var lambda = Assert.IsType<LambdaExpression>(expr);
        Assert.Empty(lambda.Parameters); // No explicit parameters
    }

    [Fact]
    public void Parse_NestedLambdas()
    {
        var expr = Parse("{ x -> { y -> x + y } }");
        var outer = Assert.IsType<LambdaExpression>(expr);
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(outer.Statements));
        Assert.IsType<LambdaExpression>(statement.Expression);
    }

    #endregion

    #region T161: Trailing Lambda Tests

    [Fact]
    public void Parse_CallWithTrailingLambda()
    {
        var expr = Parse("list.Map { x -> x * 2 }");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.NotNull(call.TrailingLambda);
    }

    [Fact]
    public void Parse_CallWithArgumentsAndTrailingLambda()
    {
        var expr = Parse("filter(predicate) { x -> x > 0 }");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.NotEmpty(call.Arguments);
        Assert.NotNull(call.TrailingLambda);
    }

    [Fact]
    public void Parse_CallWithNoParensAndTrailingLambda()
    {
        // When function takes only lambda, use explicit call syntax
        // In Silk, `run { ... }` should use `run() { ... }` or `run({ ... })`
        var expr = Parse("run() { println(42) }");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.NotNull(call.TrailingLambda);
    }

    [Fact]
    public void Parse_ChainedCallsWithTrailingLambda()
    {
        var expr = Parse("list.Filter { x -> x > 0 }.Map { x -> x * 2 }");
        var outerCall = Assert.IsType<CallExpression>(expr);
        Assert.NotNull(outerCall.TrailingLambda);
    }

    [Fact]
    public void Parse_TrailingLambdaWithMultipleStatements()
    {
        var expr = Parse("run() { a + b }");
        var call = Assert.IsType<CallExpression>(expr);
        Assert.NotNull(call.TrailingLambda);
    }

    #endregion
}
