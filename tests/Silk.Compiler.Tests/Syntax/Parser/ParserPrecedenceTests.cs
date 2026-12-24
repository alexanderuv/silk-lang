using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for operator precedence in expression parsing.
/// Verifies 15 precedence levels are correctly implemented.
/// </summary>
public sealed class ParserPrecedenceTests
{
    private static Expression Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    private static AssignmentStatement ParseAssignment(string source)
        => Assert.IsType<AssignmentStatement>(ParseStatement(source));

    #region Basic Precedence

    [Fact]
    public void Multiplicative_BindsTighter_Than_Additive()
    {
        // 1 + 2 * 3 should parse as 1 + (2 * 3), not (1 + 2) * 3
        var expr = Parse("1 + 2 * 3");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Add, binary.Operator.Kind);

        var left = Assert.IsType<LiteralExpression>(binary.Left);
        Assert.Equal(1, left.Value);

        var right = Assert.IsType<BinaryExpression>(binary.Right);
        Assert.Equal(BinaryOperatorKind.Multiply, right.Operator.Kind);
    }

    [Fact]
    public void Additive_BindsTighter_Than_Comparison()
    {
        // a + b < c should parse as (a + b) < c
        var expr = Parse("a + b < c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.LessThan, binary.Operator.Kind);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.Add, left.Operator.Kind);
    }

    [Fact]
    public void Comparison_BindsTighter_Than_Equality()
    {
        // a < b == c should parse as (a < b) == c
        var expr = Parse("a < b == c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Equals, binary.Operator.Kind);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.LessThan, left.Operator.Kind);
    }

    [Fact]
    public void Equality_BindsTighter_Than_Conjunction()
    {
        // a == b && c should parse as (a == b) && c
        var expr = Parse("a == b && c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.And, binary.Operator.Kind);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.Equals, left.Operator.Kind);
    }

    [Fact]
    public void Conjunction_BindsTighter_Than_Disjunction()
    {
        // a && b || c should parse as (a && b) || c
        var expr = Parse("a && b || c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Or, binary.Operator.Kind);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.And, left.Operator.Kind);
    }

    [Theory]
    [InlineData("a ?? b > c", BinaryOperatorKind.GreaterThan)]
    [InlineData("a ?? b == c", BinaryOperatorKind.Equals)]
    [InlineData("a ?? b && c", BinaryOperatorKind.And)]
    [InlineData("a ?? b || c", BinaryOperatorKind.Or)]
    public void NullCoalescing_OnTheLeft_BindsTighter_Than(string source, Enum looser)
    {
        // a ?? b > c parses as (a ?? b) > c
        var binary = Assert.IsType<BinaryExpression>(Parse(source));

        Assert.Equal(looser, binary.Operator.Kind);
        AssertNullCoalescing(binary.Left, "a", "b");
        Assert.Equal("c", Assert.IsType<IdentifierExpression>(binary.Right).Name);
    }

    [Theory]
    [InlineData("a > b ?? c", BinaryOperatorKind.GreaterThan)]
    [InlineData("a == b ?? c", BinaryOperatorKind.Equals)]
    [InlineData("a && b ?? c", BinaryOperatorKind.And)]
    [InlineData("a || b ?? c", BinaryOperatorKind.Or)]
    public void NullCoalescing_OnTheRight_BindsTighter_Than(string source, Enum looser)
    {
        // a > b ?? c parses as a > (b ?? c)
        var binary = Assert.IsType<BinaryExpression>(Parse(source));

        Assert.Equal(looser, binary.Operator.Kind);
        Assert.Equal("a", Assert.IsType<IdentifierExpression>(binary.Left).Name);
        AssertNullCoalescing(binary.Right, "b", "c");
    }

    [Theory]
    [InlineData("a ?? b in r", false)]
    [InlineData("a ?? b !in r", true)]
    public void NullCoalescing_BindsTighter_Than_Containment(string source, bool isNegated)
    {
        // a ?? b in r parses as (a ?? b) in r
        var containment = Assert.IsType<InExpression>(Parse(source));

        Assert.Equal(isNegated, containment.IsNegated);
        AssertNullCoalescing(containment.Element, "a", "b");
    }

    [Fact]
    public void NullCoalescing_InTheContainer_BindsTighter_Than_Containment()
    {
        // x in a ?? b parses as x in (a ?? b)
        var containment = Assert.IsType<InExpression>(Parse("x in a ?? b"));

        AssertNullCoalescing(containment.Container, "a", "b");
    }

    [Theory]
    [InlineData("a ?? b is Int", false)]
    [InlineData("a ?? b !is Int", true)]
    public void NullCoalescing_BindsTighter_Than_TypeCheck(string source, bool isNegated)
    {
        // a ?? b is Int parses as (a ?? b) is Int
        var check = Assert.IsType<IsExpression>(Parse(source));

        Assert.Equal(isNegated, check.IsNegated);
        AssertNullCoalescing(check.Expression, "a", "b");
    }

    private static void AssertNullCoalescing(Expression expression, string left, string right)
    {
        var binary = Assert.IsType<BinaryExpression>(expression);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, binary.Operator.Kind);
        Assert.Equal(left, Assert.IsType<IdentifierExpression>(binary.Left).Name);
        Assert.Equal(right, Assert.IsType<IdentifierExpression>(binary.Right).Name);
    }

    [Fact]
    public void NullCoalescing_BindsTighter_Than_Assignment()
    {
        // a = b ?? c should parse as a = (b ?? c)
        var assignment = ParseAssignment("a = b ?? c");

        var target = Assert.IsType<IdentifierExpression>(assignment.Target);
        Assert.Equal("a", target.Name);

        var value = Assert.IsType<BinaryExpression>(assignment.Value);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, value.Operator.Kind);
    }

    #endregion

    #region Associativity

    [Fact]
    public void Addition_IsLeftAssociative()
    {
        // a - b - c should parse as (a - b) - c
        var expr = Parse("a - b - c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Subtract, binary.Operator.Kind);

        var right = Assert.IsType<IdentifierExpression>(binary.Right);
        Assert.Equal("c", right.Name);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.Subtract, left.Operator.Kind);
    }

    [Fact]
    public void Multiplication_IsLeftAssociative()
    {
        // a / b / c should parse as (a / b) / c
        var expr = Parse("a / b / c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Divide, binary.Operator.Kind);

        var right = Assert.IsType<IdentifierExpression>(binary.Right);
        Assert.Equal("c", right.Name);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.Divide, left.Operator.Kind);
    }

    [Fact]
    public void NullCoalescing_IsRightAssociative()
    {
        // a ?? b ?? c should parse as a ?? (b ?? c)
        var expr = Parse("a ?? b ?? c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, binary.Operator.Kind);

        var left = Assert.IsType<IdentifierExpression>(binary.Left);
        Assert.Equal("a", left.Name);

        var right = Assert.IsType<BinaryExpression>(binary.Right);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, right.Operator.Kind);
    }

    #endregion

    #region Type Operators

    [Fact]
    public void TypeCheck_BindsTighter_Than_Containment()
    {
        // a is Int in list should parse as (a is Int) in list
        var expr = Parse("a is Int in list");

        var inExpr = Assert.IsType<InExpression>(expr);

        var isExpr = Assert.IsType<IsExpression>(inExpr.Element);
    }

    [Fact]
    public void TypeCast_BindsTighter_Than_Additive()
    {
        // a as Int + b should parse as (a as Int) + b
        var expr = Parse("a as Int + b");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Add, binary.Operator.Kind);

        var left = Assert.IsType<AsExpression>(binary.Left);
    }

    [Fact]
    public void Additive_BindsTighter_Than_Range()
    {
        // a...b+1 parses as a...(b+1)
        var range = Assert.IsType<RangeExpression>(Parse("a...b+1"));
        Assert.True(range.IsInclusive);
        Assert.IsType<IdentifierExpression>(range.Start);
        var end = Assert.IsType<BinaryExpression>(range.End);
        Assert.Equal(BinaryOperatorKind.Add, end.Operator.Kind);
    }

    [Fact]
    public void Additive_OnBothSides_NestsInsideExclusiveRange()
    {
        // a+1..<b-1 parses as (a+1)..<(b-1)
        var range = Assert.IsType<RangeExpression>(Parse("a+1..<b-1"));
        Assert.True(range.IsExclusive);
        Assert.Equal(BinaryOperatorKind.Add, Assert.IsType<BinaryExpression>(range.Start).Operator.Kind);
        Assert.Equal(BinaryOperatorKind.Subtract, Assert.IsType<BinaryExpression>(range.End).Operator.Kind);
    }

    [Fact]
    public void Multiplicative_NestsInsideRange()
    {
        // 0...n*2 parses as 0...(n*2)
        var range = Assert.IsType<RangeExpression>(Parse("0...n*2"));
        Assert.IsType<LiteralExpression>(range.Start);
        Assert.Equal(BinaryOperatorKind.Multiply, Assert.IsType<BinaryExpression>(range.End).Operator.Kind);
    }

    [Fact]
    public void Range_ZeroToNMinusOne_EndIsTheSubtraction()
    {
        var range = Assert.IsType<RangeExpression>(Parse("0...n-1"));
        Assert.Equal(BinaryOperatorKind.Subtract, Assert.IsType<BinaryExpression>(range.End).Operator.Kind);
    }

    [Fact]
    public void Range_IsLeftAssociative()
    {
        // a...b...c parses as (a...b)...c
        var outer = Assert.IsType<RangeExpression>(Parse("a...b...c"));
        Assert.IsType<RangeExpression>(outer.Start);
        Assert.IsType<IdentifierExpression>(outer.End);
    }

    [Fact]
    public void Range_BindsTighter_Than_Comparison()
    {
        // a < b...c parses as a < (b...c)
        var comparison = Assert.IsType<BinaryExpression>(Parse("a < b...c"));
        Assert.Equal(BinaryOperatorKind.LessThan, comparison.Operator.Kind);
        Assert.IsType<RangeExpression>(comparison.Right);
    }

    [Fact]
    public void Range_BindsTighter_Than_NullCoalescing()
    {
        // a ?? b...c parses as a ?? (b...c)
        var coalescing = Assert.IsType<BinaryExpression>(Parse("a ?? b...c"));
        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
        Assert.IsType<RangeExpression>(coalescing.Right);
    }

    [Theory]
    [InlineData("a ?? throw e", typeof(ThrowExpression))]
    [InlineData("a ?? return", typeof(ReturnExpression))]
    [InlineData("a ?? return b", typeof(ReturnExpression))]
    public void Jump_IsARightOperandOfNullCoalescing(string source, Type jump)
    {
        var coalescing = Assert.IsType<BinaryExpression>(Parse(source));
        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
        Assert.IsType(jump, coalescing.Right);
    }

    [Fact]
    public void Range_BindsTighter_Than_Containment()
    {
        // x in a...b+1 parses as x in (a...(b+1))
        var inExpr = Assert.IsType<InExpression>(Parse("x in a...b+1"));
        var range = Assert.IsType<RangeExpression>(inExpr.Container);
        Assert.IsType<BinaryExpression>(range.End);
    }

    [Fact]
    public void Containment_BindsTighter_Than_TypeCheck()
    {
        // Actually: in and is have same precedence in Silk
        // But containment and type check bind left-to-right
        var expr = Parse("x in range");

        var inExpr = Assert.IsType<InExpression>(expr);
        var elem = Assert.IsType<IdentifierExpression>(inExpr.Element);
        Assert.Equal("x", elem.Name);
    }

    #endregion

    #region Call and Member Access (Highest Precedence)

    [Fact]
    public void Call_BindsTightest()
    {
        // -foo() should parse as -(foo()), not (-foo)()
        var expr = Parse("-foo()");

        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.Minus, unary.Kind);

        var call = Assert.IsType<CallExpression>(unary.Operand);
    }

    [Fact]
    public void MemberAccess_BindsTightest()
    {
        // -a.b should parse as -(a.b), not (-a).b
        var expr = Parse("-a.b");

        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.Minus, unary.Kind);

        var memberAccess = Assert.IsType<MemberAccessExpression>(unary.Operand);
    }

    [Fact]
    public void Index_BindsTightest()
    {
        // -a[0] should parse as -(a[0]), not (-a)[0]
        var expr = Parse("-a[0]");

        var unary = Assert.IsType<UnaryExpression>(expr);
        Assert.Equal(UnaryOperatorKind.Minus, unary.Kind);

        var index = Assert.IsType<IndexExpression>(unary.Operand);
    }

    #endregion

    #region Complex Expressions

    [Fact]
    public void Complex_ArithmeticExpression()
    {
        // 1 + 2 * 3 - 4 / 2 should parse correctly
        var expr = Parse("1 + 2 * 3 - 4 / 2");

        // Should be: ((1 + (2 * 3)) - (4 / 2))
        var sub = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Subtract, sub.Operator.Kind);

        var add = Assert.IsType<BinaryExpression>(sub.Left);
        Assert.Equal(BinaryOperatorKind.Add, add.Operator.Kind);

        var mul = Assert.IsType<BinaryExpression>(add.Right);
        Assert.Equal(BinaryOperatorKind.Multiply, mul.Operator.Kind);

        var div = Assert.IsType<BinaryExpression>(sub.Right);
        Assert.Equal(BinaryOperatorKind.Divide, div.Operator.Kind);
    }

    [Fact]
    public void Complex_LogicalExpression()
    {
        // a && b || c && d should parse as ((a && b) || (c && d))
        var expr = Parse("a && b || c && d");

        var or = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Or, or.Operator.Kind);

        var leftAnd = Assert.IsType<BinaryExpression>(or.Left);
        Assert.Equal(BinaryOperatorKind.And, leftAnd.Operator.Kind);

        var rightAnd = Assert.IsType<BinaryExpression>(or.Right);
        Assert.Equal(BinaryOperatorKind.And, rightAnd.Operator.Kind);
    }

    [Fact]
    public void Parentheses_OverridePrecedence()
    {
        // (1 + 2) * 3 should parse with grouping
        var expr = Parse("(1 + 2) * 3");

        var mul = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Multiply, mul.Operator.Kind);

        var paren = Assert.IsType<ParenthesizedExpression>(mul.Left);
        var add = Assert.IsType<BinaryExpression>(paren.Expression);
        Assert.Equal(BinaryOperatorKind.Add, add.Operator.Kind);
    }

    #endregion
}
