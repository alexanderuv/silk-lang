using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Integer types: literal typing (rule 5.1), constant target typing, narrow-type
/// promotion and signed/unsigned separation.
/// </summary>
public sealed class BinderIntegerTests
{
    private static BoundLiteralExpression Literal(string declaration)
        => Assert.IsType<BoundLiteralExpression>(BindLastInitializer(declaration));

    [Theory]
    [InlineData("Int8", "Int8")]
    [InlineData("Int16", "Int16")]
    [InlineData("Int32", "Int")]
    [InlineData("Int", "Int")]
    [InlineData("Int64", "Long")]
    [InlineData("Long", "Long")]
    [InlineData("UInt8", "UInt8")]
    [InlineData("Byte", "UInt8")]
    [InlineData("UInt16", "UInt16")]
    [InlineData("UInt32", "UInt32")]
    [InlineData("UInt64", "UInt64")]
    public void IntegerTypeNames_ResolveToTheirType(string name, string expected)
    {
        var declaration = Assert.IsType<BoundVariableDeclaration>(BindMainBody($"let x: {name} = 1")[0]);

        Assert.Equal(expected, declaration.Variable.Type.Name);
    }

    // ---- Literal typing ----

    [Theory]
    [InlineData("5", "Int", 5)]
    [InlineData("2147483647", "Int", 2147483647)]
    [InlineData("-2147483648", "Int", -2147483648)]
    [InlineData("2147483648", "Long", 2147483648L)]
    [InlineData("-2147483649", "Long", -2147483649L)]
    [InlineData("3_000_000_000", "Long", 3000000000L)]
    [InlineData("5L", "Long", 5L)]
    [InlineData("-5L", "Long", -5L)]
    [InlineData("0xFF", "Int", 255)]
    public void UnannotatedLiteral_IsIntIfItFitsOtherwiseLong(string literal, string type, object value)
    {
        var bound = Literal($"let x = {literal}");

        Assert.Equal(type, bound.Type.Name);
        Assert.Equal(value, bound.Value.BoxedValue);
    }

    [Theory]
    [InlineData("UInt8", "255", (byte)255)]
    [InlineData("Byte", "0", (byte)0)]
    [InlineData("Int8", "-128", (sbyte)-128)]
    [InlineData("Int16", "-5", (short)-5)]
    [InlineData("UInt16", "65535", (ushort)65535)]
    [InlineData("UInt32", "42", 42u)]
    [InlineData("UInt32", "4294967295", 4294967295u)]
    [InlineData("Long", "5", 5L)]
    [InlineData("UInt64", "9223372036854775807", 9223372036854775807ul)]
    public void Literal_AdoptsTheDeclaredIntegerTypeWhenItFits(string type, string literal, object value)
    {
        var bound = Literal($"let x: {type} = {literal}");

        Assert.Equal(type == "Byte" ? "UInt8" : type, bound.Type.Name);
        Assert.Equal(value, bound.Value.BoxedValue);
    }

    [Theory]
    [InlineData("let b: Int8 = 128", "128", "Int8", 19)]
    [InlineData("let u: UInt8 = -1", "-1", "UInt8", 20)]
    [InlineData("let s: Int16 = 40000", "40000", "Int16", 20)]
    [InlineData("let u: UInt32 = -1", "-1", "UInt32", 21)]
    [InlineData("let i: Int = 2147483648", "2147483648", "Int", 18)]
    public void Literal_OutOfRangeForDeclaredType_ReportsDiagnostic(string declaration, string literal, string type, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{declaration}}
            }
            """, DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, 2, column);
        Assert.Equal($"Integer literal '{literal}' is out of range for type '{type}'", d.Message);
    }

    [Fact]
    public void LongSuffixedLiteral_DoesNotAdaptToNarrowerType()
    {
        var d = AssertSingleError("""
            func Main() {
                let x: Int = 5L
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 2, 18);
        Assert.Equal(
            "Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data; an explicit conversion is required",
            d.Message);
    }

    [Fact]
    public void LiteralArgument_AdoptsTheParameterType()
    {
        AssertNoDiagnostics("""
            func F(b: Byte, u: UInt64) {
            }
            func Main() {
                F(255, 3000000000)
            }
            """);
    }

    [Fact]
    public void LiteralReturnValue_AdoptsTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(): UInt16 {
                return 65535
            }
            func G(): Int8 = -1
            func Main() {
                F()
            }
            """);
    }

    // ---- Arithmetic on integer types ----

    [Fact]
    public void NarrowArithmetic_PromotesOperandsToInt()
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let b: Byte = 200\nlet c = b + b"));

        Assert.Same(TypeSymbol.Int, binary.Type);
        Assert.Same(TypeSymbol.Int, Assert.IsType<BoundConversionExpression>(binary.Left).Type);
        Assert.Same(TypeSymbol.Int, Assert.IsType<BoundConversionExpression>(binary.Right).Type);
    }

    [Theory]
    [InlineData("Int8", "-a")]
    [InlineData("UInt16", "+a")]
    public void NarrowUnaryOperator_PromotesToInt(string type, string expression)
    {
        var unary = Assert.IsType<BoundUnaryExpression>(BindLastInitializer($"let a: {type} = 1\nlet c = {expression}"));

        Assert.Same(TypeSymbol.Int, unary.Type);
    }

    [Fact]
    public void NarrowComparison_PromotesOperandsToInt()
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let a: Int16 = 1\nlet b: Int8 = 2\nlet c = a < b"));

        Assert.Same(TypeSymbol.Int, binary.Operator.LeftType);
        Assert.Same(TypeSymbol.Bool, binary.Type);
    }

    [Theory]
    [InlineData("Long", "Long")]
    [InlineData("UInt32", "UInt32")]
    [InlineData("UInt64", "UInt64")]
    public void LiteralOperand_AdoptsTheOtherOperandsType(string type, string resultType)
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer($"let a: {type} = 1\nlet c = a + 1"));

        Assert.Equal(resultType, binary.Type.Name);
        Assert.Equal(resultType, Assert.IsType<BoundLiteralExpression>(binary.Right).Type.Name);
    }

    [Fact]
    public void LiteralOperandThatDoesNotFit_KeepsItsType()
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let b: Byte = 1\nlet c = b + 300"));

        Assert.Same(TypeSymbol.Int, binary.Type);
    }

    [Theory]
    [InlineData("Int", "UInt32")]
    [InlineData("Long", "UInt64")]
    [InlineData("Int8", "UInt32")]
    [InlineData("UInt32", "Long")]
    [InlineData("UInt8", "Int")]
    [InlineData("Int8", "UInt8")]
    [InlineData("UInt16", "Long")]
    public void SignedAndUnsignedOperands_ReportExplicitConversionRequired(string left, string right)
    {
        var d = AssertSingleError($$"""
            func Main() {
                let i: {{left}} = 1
                let u: {{right}} = 2
                let c = i + u
            }
            """, DiagnosticDescriptors.Binder.OperandsRequireExplicitConversion, 4, 15);
        Assert.Equal(
            $"Operator '+' cannot be applied to operands of type '{left}' and '{right}' because signed and unsigned integers do not mix; convert one operand explicitly",
            d.Message);
    }

    [Fact]
    public void NegatingUnsigned_ReportsUndefinedOperator()
    {
        AssertSingleError("""
            func Main() {
                let u: UInt32 = 1
                let c = -u
            }
            """, DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 3, 13);
    }

    [Fact]
    public void IncrementingNarrowVar_KeepsItsType()
    {
        var increment = Assert.IsType<BoundIncrementExpression>(BindLastInitializer("var b: Byte = 255\nlet c = b++"));

        Assert.Same(TypeSymbol.UInt8, increment.Type);
    }

    [Fact]
    public void CompoundAssignmentOnNarrowVar_ReportsExplicitConversionRequired()
    {
        var d = AssertSingleError("""
            func Main() {
                var b: Byte = 255
                b += 1
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 3, 5);
        Assert.Equal(
            "Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; an explicit conversion is required",
            d.Message);
    }

    [Fact]
    public void CompoundAssignmentOnUnsignedVar_AcceptsLiteral()
    {
        AssertNoDiagnostics("""
            func Main() {
                var u: UInt32 = 1
                u += 1
                u *= 2
            }
            """);
    }

    [Fact]
    public void AssigningSignedToUnsigned_ReportsExplicitConversionRequired()
    {
        var d = AssertSingleError("""
            func Main() {
                let i: Int = 1
                let u: UInt32 = i
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 3, 21);
        Assert.Equal(
            "Cannot implicitly convert type 'Int' to 'UInt32' because signed and unsigned integers do not mix; an explicit conversion is required",
            d.Message);
    }

    [Theory]
    [InlineData("let x = 9223372036854775808", "9223372036854775808", 13)]
    [InlineData("let x: UInt64 = 18446744073709551615", "18446744073709551615", 21)]
    [InlineData("let x = 9223372036854775808L", "9223372036854775808", 13)]
    public void LiteralAboveLongMaximum_ReportsOutOfRangeForLong(string declaration, string literal, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{declaration}}
            }
            """, DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, 2, column);
        Assert.Equal($"Integer literal '{literal}' is out of range for type 'Long'", d.Message);
    }

    [Fact]
    public void LiteralAboveLongMaximum_DoesNotHideOtherErrors()
    {
        var (program, _) = Bind("""
            func Main() {
                let a = 18446744073709551615
                let b: Int8 = 128
            }
            """);

        Assert.Equal(2, program.Diagnostics.Count);
    }

    [Fact]
    public void NegatedLongMinimum_IsALongLiteral()
    {
        var literal = Assert.IsType<BoundLiteralExpression>(BindLastInitializer("let x = -9223372036854775808"));

        Assert.Same(TypeSymbol.Long, literal.Type);
        Assert.Equal(long.MinValue, literal.Value.BoxedValue);
    }
}
