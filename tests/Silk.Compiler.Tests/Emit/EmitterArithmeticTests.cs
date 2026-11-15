namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Integer arithmetic emits the unchecked (wrapping) IL forms.
/// </summary>
public sealed class EmitterArithmeticTests
{
    [Theory]
    [InlineData("+", "add")]
    [InlineData("-", "sub")]
    [InlineData("*", "mul")]
    [InlineData("/", "div")]
    [InlineData("%", "rem")]
    public void IntBinaryOperator_EmitsUncheckedOpcode(string op, string opcode)
    {
        var il = ILReader.Instructions($"func F(a: Int, b: Int): Int = a {op} b\nfunc Main() {{ }}", "F");

        Assert.Contains(opcode, il);
        Assert.DoesNotContain(il, instruction => instruction.Contains(".ovf", StringComparison.Ordinal));
    }

    [Fact]
    public void UnaryMinus_EmitsNeg()
    {
        Assert.Contains("neg", ILReader.MainBody("let y = 4\nlet x = -y"));
    }

    [Fact]
    public void UnaryPlus_EmitsNothing()
    {
        Assert.Equal(ILReader.MainBody("let y = 4\nlet x = y"), ILReader.MainBody("let y = 4\nlet x = +y"));
    }

    [Fact]
    public void ArithmeticOverParameters_LoadsArgumentsInOrder()
    {
        var il = ILReader.Instructions("""
            func Sum(a: Int, b: Int): Int {
                let total = a + b * 2
                return total
            }
            func Main() {
                Print(Sum(1, 2))
            }
            """, "Sum");

        ILReader.AssertInOrder(il, "ldarg.0", "ldarg.1", "mul", "add");
    }
}
