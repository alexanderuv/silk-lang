namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Each numeric conversion, implicit or by a member such as <c>ToInt()</c>, emits the matching
/// <c>conv.*</c> opcode (or none when the value is already in its target's stack representation).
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

    [Theory]
    [InlineData("Long", "Int", new[] { "conv.i4" })]
    [InlineData("UInt64", "Int", new[] { "conv.i4" })]
    [InlineData("Long", "UInt32", new[] { "conv.u4" })]
    [InlineData("Long", "UInt8", new[] { "conv.u1" })]
    [InlineData("Int", "Int8", new[] { "conv.i1" })]
    [InlineData("Int", "Int16", new[] { "conv.i2" })]
    [InlineData("Int8", "UInt16", new[] { "conv.u2" })]
    [InlineData("UInt8", "Int8", new[] { "conv.i1" })]
    // Extended by the sign of the source.
    [InlineData("Int", "UInt64", new[] { "conv.i8" })]
    [InlineData("Int8", "UInt64", new[] { "conv.i8" })]
    [InlineData("UInt32", "Long", new[] { "conv.u8" })]
    [InlineData("UInt8", "Long", new[] { "conv.u8" })]
    [InlineData("UInt64", "Float", new[] { "conv.r.un", "conv.r4" })]
    [InlineData("UInt32", "Float", new[] { "conv.r.un", "conv.r4" })]
    [InlineData("Long", "Double", new[] { "conv.r8" })]
    [InlineData("Double", "Float", new[] { "conv.r4" })]
    [InlineData("Double", "Int", new[] { "conv.i4" })]
    [InlineData("Double", "Long", new[] { "conv.i8" })]
    [InlineData("Float", "UInt32", new[] { "conv.u4" })]
    [InlineData("Float", "UInt64", new[] { "conv.u8" })]
    [InlineData("Int", "UInt32", new string[0])]
    [InlineData("Int8", "UInt32", new string[0])]
    [InlineData("UInt8", "Int", new string[0])]
    [InlineData("Long", "UInt64", new string[0])]
    [InlineData("Int8", "Int16", new string[0])]
    [InlineData("Int", "Int", new string[0])]
    [InlineData("Double", "Double", new string[0])]
    public void ConversionMember_IsInline(string from, string to, string[] conversion)
        => Assert.Equal(["ldarg.0", .. conversion, "ret"], ConvertedByMember(from, to));

    [Theory]
    [InlineData("Double", "UInt8", "ldc.r8 0", "ldc.r8 255", "conv.u1")]
    [InlineData("Double", "Int16", "ldc.r8 -32768", "ldc.r8 32767", "conv.i2")]
    [InlineData("Float", "Int8", "ldc.r4 -128", "ldc.r4 127", "conv.i1")]
    [InlineData("Float", "UInt16", "ldc.r4 0", "ldc.r4 65535", "conv.u2")]
    public void FloatingPointToNarrowInteger_IsComparedWithTheLimitsFirst(string from, string to, string min, string max, string conversion)
        => Assert.Equal(
            ["ldarg.0", "dup", min, "bge.un label", "pop", min, "dup", max, "ble.un label", "pop", max, conversion, "ret"],
            ConvertedByMember(from, to));

    private static IReadOnlyList<string> ConvertedByMember(string from, string to)
        => ILReader.Instructions($"func F(a: {from}): {to} = a.To{to}()\nfunc Main() {{ }}", "F");

    [Fact]
    public void MixedOperands_ConvertTheNarrowerOperand()
    {
        var il = ILReader.Instructions("func F(i: Int, d: Double): Double = i + d\nfunc Main() { }", "F");

        ILReader.AssertContainsRun(il, "ldarg.0", "conv.r8");
        Assert.Single(il, IsConversion);
    }

    private static bool IsConversion(string instruction) => instruction.StartsWith("conv.", StringComparison.Ordinal);
}
