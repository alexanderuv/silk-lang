namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Each implicit widening emits the matching <c>conv.*</c> opcode (or none when the
/// value is already in its target's stack representation).
/// </summary>
public class EmitterConversionTests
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
        var instructions = ILReader.MainBody($"let a: {from} = {(from == "Char" ? "'a'" : from == "Float" ? "1.5f" : "1")}\nlet b: {to} = a");

        Assert.Equal(new[] { "ldloc.0" }.Concat(conversion).Append("stloc.1"), instructions.Skip(2));
    }

    [Fact]
    public void MixedOperands_ConvertTheNarrowerOperand()
    {
        Assert.Equal(
            new[] { "ldloc.0", "conv.r8", "ldloc.1", "add", "stloc.2" },
            ILReader.MainBody("let i = 1\nlet d = 2.5\nlet c = i + d").Skip(4));
    }
}
