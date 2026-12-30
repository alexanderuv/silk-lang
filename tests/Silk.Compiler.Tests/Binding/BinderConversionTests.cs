using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Implicit numeric conversions are exactly the widenings that lose nothing; every
/// other numeric conversion needs an explicit conversion.
/// </summary>
public sealed class BinderConversionTests
{
    private static TypeSymbol Type(string name)
        => TypeSymbol.BuiltInTypes.Single(t => t.Name == name);

    [Theory]
    // Signed and unsigned chains
    [InlineData("Int8", "Int16", true)]
    [InlineData("Int8", "Long", true)]
    [InlineData("Int16", "Int", true)]
    [InlineData("Int", "Long", true)]
    [InlineData("UInt8", "UInt16", true)]
    [InlineData("UInt8", "UInt64", true)]
    [InlineData("UInt32", "UInt64", true)]
    // Exact conversions to floating point
    [InlineData("Int8", "Float", true)]
    [InlineData("UInt16", "Float", true)]
    [InlineData("Int16", "Double", true)]
    [InlineData("Int", "Double", true)]
    [InlineData("UInt32", "Double", true)]
    [InlineData("Float", "Double", true)]
    // Char joins the signed chain at Int
    [InlineData("Char", "Int", true)]
    [InlineData("Char", "Long", true)]
    // Narrowing
    [InlineData("Long", "Int", false)]
    [InlineData("Int", "Int16", false)]
    [InlineData("UInt64", "UInt32", false)]
    [InlineData("Double", "Float", false)]
    [InlineData("Double", "Long", false)]
    // Lossy to floating point
    [InlineData("Int", "Float", false)]
    [InlineData("UInt32", "Float", false)]
    [InlineData("Long", "Float", false)]
    [InlineData("Long", "Double", false)]
    [InlineData("UInt64", "Double", false)]
    // Signed and unsigned never mix
    [InlineData("UInt8", "Int16", false)]
    [InlineData("UInt8", "Int", false)]
    [InlineData("Int", "UInt32", false)]
    [InlineData("Int8", "UInt64", false)]
    // Char is not otherwise numeric
    [InlineData("Char", "Int16", false)]
    [InlineData("Char", "UInt16", false)]
    [InlineData("Char", "Double", false)]
    [InlineData("Int", "Char", false)]
    [InlineData("UInt16", "Char", false)]
    public void ImplicitConversionTable(string from, string to, bool expected)
    {
        Assert.Equal(expected, Conversions.IsImplicit(Type(from), Type(to)));
    }

    // ---- Where conversions apply ----

    [Fact]
    public void LocalInitializer_Widens()
    {
        var conversion = Assert.IsType<BoundConversionExpression>(BindLastInitializer("let i = 10\nlet l: Long = i"));

        Assert.Same(TypeSymbol.Long, conversion.Type);
        Assert.Same(TypeSymbol.Int, conversion.Operand.Type);
    }

    [Fact]
    public void ArgumentsReturnsAndAssignments_Widen()
    {
        AssertNoDiagnostics("""
            func TakesLong(x: Long) {
            }
            func GivesDouble(i: Int): Double {
                return i
            }
            func InferredFloat(b: Byte): Double = b
            func Main() {
                let i = 1
                TakesLong(i)
                var d = 0.5
                d = i
                d += i
                var l = 1L
                l += i
                let fromChar: Int = 'a'
            }
            """);
    }

    [Theory]
    [InlineData("Int", "Long", "Long")]
    [InlineData("Long", "Int", "Long")]
    [InlineData("Int", "Double", "Double")]
    [InlineData("Float", "Double", "Double")]
    [InlineData("UInt8", "UInt32", "UInt32")]
    [InlineData("UInt16", "UInt64", "UInt64")]
    [InlineData("Int8", "Float", "Float")]
    [InlineData("Int8", "Long", "Long")]
    [InlineData("Int16", "Int", "Int")]
    [InlineData("Int16", "Int8", "Int")]
    [InlineData("UInt16", "UInt8", "Int")]
    [InlineData("UInt32", "UInt64", "UInt64")]
    public void MixedOperands_ConvertToTheTypeTheOtherWidensTo(string left, string right, string result)
    {
        var binary = Assert.IsType<BoundBinaryExpression>(
            BindLastInitializer($"let a: {left} = 1\nlet b: {right} = 2\nlet c = a + b"));

        Assert.Equal(result, binary.Type.Name);
        Assert.Equal(result, binary.Left.Type.Name);
        Assert.Equal(result, binary.Right.Type.Name);
    }

    [Theory]
    [InlineData("Float", "1", 1f)]
    [InlineData("Double", "-16", -16d)]
    [InlineData("Float", "16777216", 16777216f)]
    [InlineData("Double", "3000000000", 3000000000d)]
    public void IntegerLiteral_AdoptsAFloatingPointTypeWhenExact(string type, string literal, object value)
    {
        var bound = Assert.IsType<BoundLiteralExpression>(BindLastInitializer($"let x: {type} = {literal}"));

        Assert.Equal(type, bound.Type.Name);
        Assert.Equal(value, bound.Value.BoxedValue);
    }

    [Fact]
    public void IntegerLiteralOperand_AdoptsFloatOperandType()
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer("let f = 1.5f\nlet c = f * 2"));

        Assert.Same(TypeSymbol.Float, binary.Type);
    }

    // ---- Lossy conversions: one test per category ----

    [Theory]
    [InlineData("let i: Int = 1", "let f: Float = i", "Int", "Float", "the conversion could lose data")]
    [InlineData("let l: Long = 1", "let d: Double = l", "Long", "Double", "the conversion could lose data")]
    [InlineData("let u: UInt64 = 1", "let d: Double = u", "UInt64", "Double", "the conversion could lose data")]
    [InlineData("let l: Long = 1", "let n: Int = l", "Long", "Int", "the conversion could lose data")]
    [InlineData("let d = 1.5", "let f: Float = d", "Double", "Float", "the conversion could lose data")]
    [InlineData("let d = 1.5", "let n: Long = d", "Double", "Long", "the conversion could lose data")]
    [InlineData("let i: Int = 1", "let u: UInt32 = i", "Int", "UInt32", "signed and unsigned integers do not mix")]
    [InlineData("let b: Byte = 1", "let s: Int16 = b", "UInt8", "Int16", "signed and unsigned integers do not mix")]
    [InlineData("let i: Int = 1", "let f: Float = 16777217", "Int", "Float", "the conversion could lose data")]
    public void LossyConversion_ReportsExplicitConversionRequired(string setup, string declaration, string from, string to, string reason)
    {
        var (program, _) = Bind($$"""
            func Main() {
                {{setup}}
                {{declaration}}
            }
            """);

        var d = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.ExplicitConversionRequired.Id, d.Descriptor.Id);
        Assert.Equal($"Cannot implicitly convert type '{from}' to '{to}' because {reason}; use 'To{to}()' to convert it", d.Message);
    }

    [Theory]
    [InlineData("Long", "Double")]
    [InlineData("Int", "Float")]
    [InlineData("UInt64", "Float")]
    public void OperandsWithNoExactCommonType_ReportExplicitConversionRequired(string left, string right)
    {
        var d = AssertSingleError($$"""
            func Main() {
                let a: {{left}} = 1
                let b: {{right}} = 2
                let c = a + b
            }
            """, DiagnosticDescriptors.Binder.OperandsRequireExplicitConversion, 4, 15);
        Assert.Equal(
            $"Operator '+' cannot be applied to operands of type '{left}' and '{right}' because neither converts to the other without losing data; convert one operand explicitly",
            d.Message);
    }

    [Fact]
    public void LongPlusDoubleLiteral_ReportsExplicitConversionRequired()
    {
        AssertSingleError("""
            func Main() {
                let l: Long = 1
                let c = l + 1.5
            }
            """, DiagnosticDescriptors.Binder.OperandsRequireExplicitConversion, 3, 15);
    }

    [Fact]
    public void LossyArgument_ReportsExplicitConversionRequired()
    {
        AssertSingleError("""
            func TakesInt(x: Int) {
            }
            func Main() {
                let l = 5L
                TakesInt(l)
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 5, 14);
    }

    [Theory]
    [InlineData("let c: Char = \"a\"", "SILK2009 1:32: Cannot convert type 'String' to 'Char'\n1:32: write 'a' with single quotes")]
    [InlineData("let c: Char = \"'\"", "SILK2009 1:32: Cannot convert type 'String' to 'Char'\n1:32: write '\\'' with single quotes")]
    [InlineData("let c: Char = \"\\\\\"", "SILK2009 1:32: Cannot convert type 'String' to 'Char'\n1:32: write '\\\\' with single quotes")]
    [InlineData("let d: System.Decimal = 1.5", "SILK2009 1:42: Cannot convert type 'Double' to 'Decimal'\n1:42: use 'Decimal(...)' to convert it")]
    [InlineData("let n: Int = 2 * 1.5", "SILK2026 1:31: Cannot implicitly convert type 'Double' to 'Int' because the conversion could lose data; put it in parentheses and use 'ToInt()' to convert it")]
    [InlineData("let i = 5; let n: Int8 = -i", "SILK2026 1:43: Cannot implicitly convert type 'Int' to 'Int8' because the conversion could lose data; put it in parentheses and use 'ToInt8()' to convert it")]
    [InlineData("let n: Int? = a", "SILK2009 1:32: Cannot convert type 'Any' to 'Int?'\n1:32: use 'as Int?' to convert it")]
    [InlineData("var n: Long = 0; Int.TryParse(\"1\", &n)", "SILK2094 1:54: Parameter 'result' of 'Int.TryParse' needs a variable of type 'Int', not 'Long'")]
    public void ValueOfAnotherType_SaysHowToConvertIt(string statement, string error)
        => AssertErrors($"func F(a: Any) {{ {statement} }}\nfunc Main() {{ }}", error);

    [Fact]
    public void LossyCompoundAssignment_ReportsExplicitConversionRequired()
    {
        AssertSingleError("""
            func Main() {
                var i = 1
                i += 2L
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 3, 5);
    }
}
