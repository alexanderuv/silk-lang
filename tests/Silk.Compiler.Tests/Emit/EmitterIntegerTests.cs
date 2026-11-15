namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Integer types: literals of every width, unsigned IL forms, narrow promotion
/// and wrap-around increments.
/// </summary>
public sealed class EmitterIntegerTests
{
    [Theory]
    [InlineData("let x = 3000000000", "ldc.i8 3000000000")]
    [InlineData("let x = 5L", "ldc.i8 5")]
    [InlineData("let x: UInt32 = 4294967295", "ldc.i4.m1")]
    [InlineData("let x: UInt64 = 9223372036854775807", "ldc.i8 9223372036854775807")]
    [InlineData("let x: Byte = 255", "ldc.i4 255")]
    [InlineData("let x: Int8 = -128", "ldc.i4.s -128")]
    [InlineData("let x = -2147483648", "ldc.i4 -2147483648")]
    public void IntegerLiteral_LoadsItsValueAtItsWidth(string declaration, string load)
    {
        Assert.Contains(load, ILReader.MainBody(declaration));
    }

    [Theory]
    [InlineData("/", "div.un")]
    [InlineData("%", "rem.un")]
    [InlineData("<", "clt.un")]
    [InlineData(">", "cgt.un")]
    public void UnsignedOperator_UsesUnsignedOpcode(string op, string opcode)
    {
        var il = ILReader.Instructions($"func F(a: UInt32, b: UInt32) = a {op} b\nfunc Main() {{ }}", "F");

        Assert.Equal(["ldarg.0", "ldarg.1", opcode, "ret"], il);
    }

    [Fact]
    public void UnsignedLessOrEqual_NegatesUnsignedGreaterThan()
    {
        var il = ILReader.Instructions("func F(a: UInt64, b: UInt64) = a <= b\nfunc Main() { }", "F");

        Assert.Equal(["ldarg.0", "ldarg.1", "cgt.un", "ldc.i4.0", "ceq", "ret"], il);
    }

    [Fact]
    public void NarrowArithmetic_NeedsNoConversionCode()
    {
        var il = ILReader.Instructions("func F(b: Byte) = b + b\nfunc Main() { }", "F");

        Assert.Contains("add", il);
        Assert.DoesNotContain(il, IsConversion);
    }

    [Fact]
    public void LongPlusLiteral_LoadsTheLiteralAsLong()
    {
        var il = ILReader.Instructions("func F(l: Long) = l + 1\nfunc Main() { }", "F");

        Assert.Contains("ldc.i8 1", il);
        Assert.DoesNotContain(il, IsConversion);
    }

    [Theory]
    [InlineData("Byte", "conv.u1")]
    [InlineData("Int8", "conv.i1")]
    [InlineData("Int16", "conv.i2")]
    [InlineData("UInt16", "conv.u2")]
    public void NarrowIncrement_TruncatesBackToItsType(string type, string conversion)
    {
        ILReader.AssertContainsRun(ILReader.MainBody($"var b: {type} = 1\nb++"), "add", conversion);
    }

    [Fact]
    public void LongIncrement_AddsLongOne()
    {
        ILReader.AssertContainsRun(ILReader.MainBody("var l = 1L\nl++"), "ldc.i8 1", "add");
    }

    private static bool IsConversion(string instruction) => instruction.StartsWith("conv.", StringComparison.Ordinal);
}
