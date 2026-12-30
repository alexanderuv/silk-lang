using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Comparison, equality and logical operators resolve through the operator table.
/// </summary>
public sealed class BinderComparisonTests
{
    [Theory]
    [InlineData("1 < 2", BoundBinaryOperatorKind.LessThan)]
    [InlineData("1 <= 2", BoundBinaryOperatorKind.LessThanOrEqual)]
    [InlineData("1 > 2", BoundBinaryOperatorKind.GreaterThan)]
    [InlineData("1 >= 2", BoundBinaryOperatorKind.GreaterThanOrEqual)]
    [InlineData("1 == 2", BoundBinaryOperatorKind.Equal)]
    [InlineData("1 != 2", BoundBinaryOperatorKind.NotEqual)]
    [InlineData("true == false", BoundBinaryOperatorKind.Equal)]
    [InlineData("true != false", BoundBinaryOperatorKind.NotEqual)]
    [InlineData("\"a\" == \"b\"", BoundBinaryOperatorKind.StringEqual)]
    [InlineData("\"a\" != \"b\"", BoundBinaryOperatorKind.StringNotEqual)]
    [InlineData("true && false", BoundBinaryOperatorKind.LogicalAnd)]
    [InlineData("true || false", BoundBinaryOperatorKind.LogicalOr)]
    public void Operator_ResolvesToBoolResult(string expression, Enum expected)
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer($"let x = {expression}"));

        Assert.Equal(expected, binary.Operator.Kind);
        Assert.Same(TypeSymbol.Bool, binary.Type);
    }

    [Fact]
    public void LogicalNot_OnBool_Resolves()
    {
        var unary = Assert.IsType<BoundUnaryExpression>(BindLastInitializer("let x = !false"));

        Assert.Equal(BoundUnaryOperatorKind.LogicalNegation, unary.Operator.Kind);
        Assert.Same(TypeSymbol.Bool, unary.Type);
    }

    [Fact]
    public void Precedence_ComparisonBindsTighterThanLogical()
    {
        var and = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let x = 1 < 2 && !false"));

        Assert.Equal(BoundBinaryOperatorKind.LogicalAnd, and.Operator.Kind);
        Assert.Equal(BoundBinaryOperatorKind.LessThan, Assert.IsType<BoundBinaryExpression>(and.Left).Operator.Kind);
        Assert.IsType<BoundUnaryExpression>(and.Right);
    }

    [Fact]
    public void EqualityBetweenDifferentTypes_ReportsUndefinedOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = 1 == "1"
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 15);
        Assert.Equal("Operator '==' cannot be applied to operands of type 'Int' and 'String'", d.Message);
    }

    [Fact]
    public void ComparingIntWithBool_ReportsUndefinedOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = 1 < true
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 15);
        Assert.Equal("Operator '<' cannot be applied to operands of type 'Int' and 'Bool'", d.Message);
    }

    [Fact]
    public void ComparingBools_ReportsUndefinedOperator()
    {
        AssertSingleError("""
            func Main() {
                let x = true < false
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 18);
    }

    [Fact]
    public void LogicalNotOnInt_ReportsUndefinedUnaryOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = !5
            }
            """, DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 2, 13);
        Assert.Equal("Operator '!' cannot be applied to an operand of type 'Int'", d.Message);
    }

    [Fact]
    public void LogicalAndOnInts_ReportsEachOperand()
        => AssertErrors(
            "func Main() { let x = 1 && 2 }",
            "SILK2029 1:23: A condition must be of type 'Bool', not 'Int'",
            "SILK2029 1:28: A condition must be of type 'Bool', not 'Int'");

    [Theory]
    [InlineData("===")]
    [InlineData("!==")]
    public void ReferentialEqualityOnPrimitives_ReportsUndefinedOperator(string op)
    {
        var d = AssertSingleError($$"""
            func Main() {
                let x = 1 {{op}} 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 15);
        Assert.Equal($"Operator '{op}' cannot be applied to operands of type 'Int' and 'Int'", d.Message);
    }
}
