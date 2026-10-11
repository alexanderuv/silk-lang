namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Integer arithmetic emits the unchecked (wrapping) IL forms.
/// </summary>
public class EmitterArithmeticTests
{
    [Theory]
    [InlineData("+", "add")]
    [InlineData("-", "sub")]
    [InlineData("*", "mul")]
    [InlineData("/", "div")]
    [InlineData("%", "rem")]
    public void IntBinaryOperator_EmitsUncheckedOpcode(string op, string opcode)
    {
        Assert.Equal(
            new[] { "ldc.i4.7", "ldc.i4.2", opcode, "stloc.0" },
            ILReader.MainBody($"let x = 7 {op} 2"));
    }

    [Fact]
    public void UnaryMinus_EmitsNeg()
    {
        Assert.Equal(
            new[] { "ldc.i4.4", "stloc.0", "ldloc.0", "neg", "stloc.1" },
            ILReader.MainBody("let y = 4\nlet x = -y"));
    }

    [Fact]
    public void UnaryPlus_EmitsNothing()
    {
        Assert.Equal(
            new[] { "ldc.i4.4", "stloc.0", "ldloc.0", "stloc.1" },
            ILReader.MainBody("let y = 4\nlet x = +y"));
    }

    [Fact]
    public void ArithmeticOverParameters_LoadsArgumentsInOrder()
    {
        var instructions = ILReader.Instructions("""
            func Sum(a: Int, b: Int): Int {
                let total = a + b * 2
                return total
            }
            func Main() {
                Print(Sum(1, 2))
            }
            """, "Sum");

        Assert.Equal(
            new[] { "ldarg.0", "ldarg.1", "ldc.i4.2", "mul", "add", "stloc.0", "ldloc.0", "ret" },
            instructions);
    }
}
