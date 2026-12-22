using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Float, Double and Char literals and operators.
/// </summary>
public sealed class BinderFloatAndCharTests
{
    [Theory]
    [InlineData("3.14", "Double", 3.14)]
    [InlineData("1.5e10", "Double", 1.5e10)]
    [InlineData("-0.5", "Double", -0.5)]
    [InlineData("3.14f", "Float", 3.14f)]
    [InlineData("'A'", "Char", 'A')]
    public void Literal_HasItsType(string literal, string type, object value)
    {
        var bound = Assert.IsType<BoundLiteralExpression>(BindLastInitializer($"let x = {literal}"));

        Assert.Equal(type, bound.Type.Name);
        Assert.Equal(value, bound.Value.BoxedValue);
    }

    [Theory]
    [InlineData("Double", "+", BoundBinaryOperatorKind.Addition)]
    [InlineData("Double", "%", BoundBinaryOperatorKind.Remainder)]
    [InlineData("Float", "*", BoundBinaryOperatorKind.Multiplication)]
    [InlineData("Float", "/", BoundBinaryOperatorKind.Division)]
    public void FloatingPointArithmetic_KeepsTheType(string type, string op, Enum kind)
    {
        var literal = type == "Float" ? "1.5f" : "1.5";
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer($"let a = {literal}\nlet c = a {op} a"));

        Assert.Equal(kind, binary.Operator.Kind);
        Assert.Equal(type, binary.Type.Name);
    }

    [Theory]
    [InlineData("'a' < 'b'", BoundBinaryOperatorKind.LessThan)]
    [InlineData("'a' >= 'b'", BoundBinaryOperatorKind.GreaterThanOrEqual)]
    [InlineData("'a' == 'b'", BoundBinaryOperatorKind.Equal)]
    [InlineData("'a' != 'b'", BoundBinaryOperatorKind.NotEqual)]
    [InlineData("1.5 <= 2.5", BoundBinaryOperatorKind.LessThanOrEqual)]
    public void CharAndFloatingPointComparison_ProducesBool(string expression, Enum kind)
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer($"let c = {expression}"));

        Assert.Equal(kind, binary.Operator.Kind);
        Assert.Same(TypeSymbol.Bool, binary.Type);
    }

    [Fact]
    public void IncrementOnDoubleVar_Binds()
    {
        var increment = Assert.IsType<BoundIncrementExpression>(BindLastInitializer("var d = 1.5\nlet c = ++d"));

        Assert.Same(TypeSymbol.Double, increment.Type);
    }

    [Fact]
    public void DoubleLiteralForFloat_ReportsExplicitConversionRequired()
    {
        var d = AssertSingleError("""
            func Main() {
                let f: Float = 3.14
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 2, 20);
        Assert.Equal(
            "Cannot implicitly convert type 'Double' to 'Float' because the conversion could lose data; use 'ToFloat()' to convert it",
            d.Message);
    }

    [Theory]
    [InlineData("'a' + 1", "+", "Char", "Int")]
    [InlineData("'a' - 1L", "-", "Char", "Long")]
    public void CharArithmetic_ReportsUndefinedOperator(string expression, string op, string left, string right)
    {
        var d = AssertSingleError($$"""
            func Main() {
                let c = {{expression}}
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 17);
        Assert.Equal($"Operator '{op}' cannot be applied to operands of type '{left}' and '{right}'", d.Message);
    }

    [Theory]
    [InlineData("UInt16", "==")]
    [InlineData("UInt8", "<")]
    [InlineData("Int16", ">=")]
    [InlineData("Double", "!=")]
    public void CharComparedWithATypeItDoesNotConvertTo_ReportsUndefinedOperator(string type, string op)
    {
        var d = AssertSingleError($$"""
            func Main() {
                let n: {{type}} = 97
                let c = 'a' {{op}} n
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 3, 17);
        Assert.Equal($"Operator '{op}' cannot be applied to operands of type 'Char' and '{type}'", d.Message);
    }

    [Fact]
    public void NegatingChar_ReportsUndefinedOperator()
    {
        AssertSingleError("""
            func Main() {
                let c = -'a'
            }
            """, DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 2, 13);
    }

    [Fact]
    public void IncrementingChar_ReportsUndefinedOperator()
    {
        AssertSingleError("""
            func Main() {
                var c = 'a'
                c++
            }
            """, DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 3, 6);
    }

    [Fact]
    public void CharEqualsString_ReportsUndefinedOperator()
    {
        AssertSingleError("""
            func Main() {
                let c = 'a' == "a"
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 17);
    }
}
