namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Float, Double and Char literals and operators.
/// </summary>
public class EmitterFloatAndCharTests
{
    [Theory]
    [InlineData("let x = 1.5", "ldc.r8 1.5")]
    [InlineData("let x = 3.25f", "ldc.r4 3.25")]
    [InlineData("let x = 'A'", "ldc.i4.s 65")]
    public void Literal_LoadsItsValue(string declaration, string load)
    {
        Assert.Equal(new[] { load, "stloc.0" }, ILReader.MainBody(declaration));
    }

    [Theory]
    [InlineData("<", new[] { "clt" })]
    [InlineData("<=", new[] { "cgt.un", "ldc.i4.0", "ceq" })]
    [InlineData(">=", new[] { "clt.un", "ldc.i4.0", "ceq" })]
    public void DoubleComparison_IsFalseForNaN(string op, string[] compare)
    {
        var instructions = ILReader.MainBody($"let a = 1.5\nlet b = 2.5\nlet c = a {op} b").Skip(4).SkipLast(1);

        Assert.Equal(new[] { "ldloc.0", "ldloc.1" }.Concat(compare), instructions);
    }

    [Fact]
    public void DoubleRemainder_UsesRem()
    {
        Assert.Equal(
            new[] { "ldloc.0", "ldloc.1", "rem", "stloc.2" },
            ILReader.MainBody("let a = 7.5\nlet b = 2.0\nlet c = a % b").Skip(4));
    }

    [Theory]
    [InlineData("var f = 1.5f", "ldc.r4 1")]
    [InlineData("var f = 1.5", "ldc.r8 1")]
    public void FloatingPointIncrement_AddsOneOfTheSameType(string declaration, string one)
    {
        Assert.Equal(
            new[] { "ldloc.0", one, "add", "stloc.0" },
            ILReader.MainBody($"{declaration}\nf++").Skip(2));
    }
}
