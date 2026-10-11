namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Integer types: literals of every width, unsigned IL forms, narrow promotion
/// and wrap-around increments.
/// </summary>
public class EmitterIntegerTests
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
        Assert.Equal(new[] { load, "stloc.0" }, ILReader.MainBody(declaration));
    }

    [Theory]
    [InlineData("/", "div.un")]
    [InlineData("%", "rem.un")]
    [InlineData("<", "clt.un")]
    [InlineData(">", "cgt.un")]
    public void UnsignedOperator_UsesUnsignedOpcode(string op, string opcode)
    {
        var instructions = ILReader.MainBody($"let a: UInt32 = 7\nlet b: UInt32 = 2\nlet c = a {op} b");

        Assert.Equal(new[] { "ldloc.0", "ldloc.1", opcode, "stloc.2" }, instructions.Skip(4));
    }

    [Fact]
    public void UnsignedLessOrEqual_NegatesUnsignedGreaterThan()
    {
        var instructions = ILReader.MainBody("let a: UInt64 = 7\nlet b: UInt64 = 2\nlet c = a <= b");

        Assert.Equal(new[] { "ldloc.0", "ldloc.1", "cgt.un", "ldc.i4.0", "ceq", "stloc.2" }, instructions.Skip(4));
    }

    [Fact]
    public void NarrowArithmetic_NeedsNoConversionCode()
    {
        Assert.Equal(
            new[] { "ldloc.0", "ldloc.0", "add", "stloc.1" },
            ILReader.MainBody("let b: Byte = 200\nlet c = b + b").Skip(2));
    }

    [Fact]
    public void LongPlusLiteral_LoadsTheLiteralAsLong()
    {
        Assert.Equal(
            new[] { "ldloc.0", "ldc.i8 1", "add", "stloc.1" },
            ILReader.MainBody("let l = 5L\nlet c = l + 1").Skip(2));
    }

    [Theory]
    [InlineData("Byte", "conv.u1")]
    [InlineData("Int8", "conv.i1")]
    [InlineData("Int16", "conv.i2")]
    [InlineData("UInt16", "conv.u2")]
    public void NarrowIncrement_TruncatesBackToItsType(string type, string conversion)
    {
        Assert.Equal(
            new[] { "ldloc.0", "ldc.i4.1", "add", conversion, "stloc.0" },
            ILReader.MainBody($"var b: {type} = 1\nb++").Skip(2));
    }

    [Fact]
    public void LongIncrement_AddsLongOne()
    {
        Assert.Equal(
            new[] { "ldloc.0", "ldc.i8 1", "add", "stloc.0" },
            ILReader.MainBody("var l = 1L\nl++").Skip(2));
    }
}
