using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Arithmetic operators resolve through the operator table to typed bound nodes.
/// </summary>
public class BinderArithmeticTests
{
    [Theory]
    [InlineData("+", BoundBinaryOperatorKind.Addition)]
    [InlineData("-", BoundBinaryOperatorKind.Subtraction)]
    [InlineData("*", BoundBinaryOperatorKind.Multiplication)]
    [InlineData("/", BoundBinaryOperatorKind.Division)]
    [InlineData("%", BoundBinaryOperatorKind.Remainder)]
    public void IntArithmetic_ResolvesToIntOperator(string op, BoundBinaryOperatorKind expected)
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer($"let x = 7 {op} 2"));

        Assert.Equal(expected, binary.Operator.Kind);
        Assert.Same(TypeSymbol.Int, binary.Type);
    }

    [Fact]
    public void Precedence_MultiplicationBindsTighterThanAddition()
    {
        var add = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let x = 1 + 2 * 3"));

        Assert.Equal(BoundBinaryOperatorKind.Addition, add.Operator.Kind);
        Assert.IsType<BoundLiteralExpression>(add.Left);
        var mul = Assert.IsType<BoundBinaryExpression>(add.Right);
        Assert.Equal(BoundBinaryOperatorKind.Multiplication, mul.Operator.Kind);
    }

    [Fact]
    public void Parentheses_OverridePrecedence()
    {
        var mul = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let x = (1 + 2) * 3"));

        Assert.Equal(BoundBinaryOperatorKind.Multiplication, mul.Operator.Kind);
        var add = Assert.IsType<BoundBinaryExpression>(mul.Left);
        Assert.Equal(BoundBinaryOperatorKind.Addition, add.Operator.Kind);
    }

    [Theory]
    [InlineData("-", BoundUnaryOperatorKind.Negation)]
    [InlineData("+", BoundUnaryOperatorKind.Identity)]
    public void UnaryOperators_OnInt_ResolveToIntOperator(string op, BoundUnaryOperatorKind expected)
    {
        var unary = Assert.IsType<BoundUnaryExpression>(BindLastInitializer($"let y = 4\nlet x = {op}y"));

        Assert.Equal(expected, unary.Operator.Kind);
        Assert.Same(TypeSymbol.Int, unary.Type);
    }

    [Fact]
    public void Arithmetic_OverParametersAndLocals_Binds()
    {
        var program = AssertNoDiagnostics("""
            func Sum(a: Int, b: Int): Int {
                let total = a + b * 2
                return total
            }
            func Main() {
                Print(Sum(1, 2))
            }
            """);

        var sum = program.Functions.Single(f => f.Symbol.Name == "Sum");
        var declaration = Assert.IsType<BoundVariableDeclaration>(sum.Body.Statements[0]);
        Assert.Same(TypeSymbol.Int, declaration.Variable.Type);
    }

    [Fact]
    public void BoolPlusInt_ReportsUndefinedOperatorAtOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = true + 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 18);
        Assert.Equal("Operator '+' cannot be applied to operands of type 'Bool' and 'Int'", d.Message);
    }

    [Fact]
    public void StringMinusInt_ReportsUndefinedOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = "a" - 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 17);
        Assert.Equal("Operator '-' cannot be applied to operands of type 'String' and 'Int'", d.Message);
    }

    [Fact]
    public void NegatingBool_ReportsUndefinedUnaryOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = -true
            }
            """, DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 2, 13);
        Assert.Equal("Operator '-' cannot be applied to an operand of type 'Bool'", d.Message);
    }

    [Fact]
    public void ErrorOperand_DoesNotCascade()
    {
        AssertSingleError("""
            func Main() {
                let x = nope + 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 13);
    }

    [Fact]
    public void UnitOperand_ReportsNoValue()
    {
        AssertSingleError("""
            func Main() {
                let x = Print("a") + 1
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 13);
    }

    [Fact]
    public void OperatorTable_DefinesIntArithmeticAndNothingForBool()
    {
        var add = OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeSymbol.Int, TypeSymbol.Int);

        Assert.NotNull(add);
        Assert.Equal(BoundBinaryOperatorKind.Addition, add.Kind);
        Assert.Same(TypeSymbol.Int, add.ResultType);
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeSymbol.Bool, TypeSymbol.Bool));
        Assert.Null(OperatorTable.LookupUnary(UnaryOperatorKind.Minus, TypeSymbol.String));
    }
}
