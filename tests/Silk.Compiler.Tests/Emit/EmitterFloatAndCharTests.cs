namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Float, Double and Char literals and operators.
/// </summary>
public sealed class EmitterFloatAndCharTests
{
    [Theory]
    [InlineData("let x = 1.5", "ldc.r8 1.5")]
    [InlineData("let x = 3.25f", "ldc.r4 3.25")]
    [InlineData("let x = 'A'", "ldc.i4.s 65")]
    public void Literal_LoadsItsValue(string declaration, string load)
    {
        Assert.Contains(load, ILReader.MainBody(declaration));
    }

    [Theory]
    [InlineData("<", new[] { "clt" })]
    [InlineData("<=", new[] { "cgt.un", "ldc.i4.0", "ceq" })]
    [InlineData(">=", new[] { "clt.un", "ldc.i4.0", "ceq" })]
    public void DoubleComparison_IsFalseForNaN(string op, string[] compare)
    {
        var il = ILReader.Instructions($"func F(a: Double, b: Double): Bool = a {op} b\nfunc Main() {{ }}", "F");

        Assert.Equal(["ldarg.0", "ldarg.1", .. compare, "ret"], il);
    }

    [Fact]
    public void DoubleRemainder_UsesRem()
    {
        Assert.Contains("rem", ILReader.Instructions("func F(a: Double, b: Double): Double = a % b\nfunc Main() { }", "F"));
    }

    [Theory]
    [InlineData("var f = 1.5f", "ldc.r4 1")]
    [InlineData("var f = 1.5", "ldc.r8 1")]
    public void FloatingPointIncrement_AddsOneOfTheSameType(string declaration, string one)
    {
        var il = ILReader.MainBody($"{declaration}\nf++");

        ILReader.AssertContainsRun(il, one, "add");
        Assert.DoesNotContain(il, instruction => instruction.StartsWith("conv.", StringComparison.Ordinal));
    }
}
