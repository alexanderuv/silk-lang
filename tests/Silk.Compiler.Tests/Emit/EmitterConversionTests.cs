namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Each implicit widening emits the matching <c>conv.*</c> opcode (or none when the
/// value is already in its target's stack representation).
/// </summary>
public sealed class EmitterConversionTests
{
    [Theory]
    [InlineData("Int8", "Long", new[] { "conv.i8" })]
    [InlineData("Int", "Long", new[] { "conv.i8" })]
    [InlineData("UInt8", "UInt64", new[] { "conv.u8" })]
    [InlineData("UInt32", "UInt64", new[] { "conv.u8" })]
    [InlineData("Char", "Long", new[] { "conv.u8" })]
    [InlineData("Int", "Double", new[] { "conv.r8" })]
    [InlineData("UInt32", "Double", new[] { "conv.r.un", "conv.r8" })]
    [InlineData("UInt16", "Float", new[] { "conv.r4" })]
    [InlineData("Int16", "Float", new[] { "conv.r4" })]
    [InlineData("Float", "Double", new[] { "conv.r8" })]
    [InlineData("Int16", "Int", new string[0])]
    [InlineData("UInt8", "UInt32", new string[0])]
    [InlineData("Char", "Int", new string[0])]
    public void Widening_EmitsConversionOpcode(string from, string to, string[] conversion)
    {
        var il = ILReader.Instructions($"func F(a: {from}): {to} = a\nfunc Main() {{ }}", "F");

        Assert.Equal(conversion, il.Where(IsConversion));
    }

    [Fact]
    public void MixedOperands_ConvertTheNarrowerOperand()
    {
        var il = ILReader.Instructions("func F(i: Int, d: Double): Double = i + d\nfunc Main() { }", "F");

        ILReader.AssertContainsRun(il, "ldarg.0", "conv.r8");
        Assert.Single(il, IsConversion);
    }

    private static bool IsConversion(string instruction) => instruction.StartsWith("conv.", StringComparison.Ordinal);
}
