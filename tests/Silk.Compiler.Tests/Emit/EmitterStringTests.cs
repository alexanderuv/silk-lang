namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Templates and concatenation convert each value with the shared value-to-string
/// conversion and join the pieces with <c>String.Concat</c>.
/// </summary>
public class EmitterStringTests
{
    private const string ToInvariantString = "call CultureInfo::get_InvariantCulture";

    [Fact]
    public void StringPlusInt_ConvertsTheIntThenConcatenates()
    {
        Assert.Equal(
            new[] { "ldstr \"n=\"", "ldc.i4.5", ToInvariantString, "call Convert::ToString", "call String::Concat", "stloc.0" },
            ILReader.MainBody("let s = \"n=\" + 5"));
    }

    [Fact]
    public void StringPlusString_ConcatenatesWithoutConversion()
    {
        Assert.Equal(
            new[] { "ldstr \"a\"", "ldstr \"b\"", "call String::Concat", "stloc.0" },
            ILReader.MainBody("let s = \"a\" + \"b\""));
    }

    [Fact]
    public void TemplateWithFewParts_UsesConcatOverload()
    {
        Assert.Equal(
            new[] { "ldstr \"a\"", "ldloc.0", "ldstr \"b\"", "call String::Concat", "stloc.1" },
            ILReader.MainBody("let x = \"X\"\nlet s = \"a${x}b\"").Skip(2));
    }

    [Fact]
    public void TemplateWithManyParts_ConcatenatesAnArray()
    {
        var instructions = ILReader.MainBody("let x = \"X\"\nlet s = \"1$x 2$x 3$x\"");

        Assert.Contains("newarr String", instructions);
        Assert.Equal("call String::Concat", instructions[^2]);
    }

    [Fact]
    public void TemplateOfSingleInterpolation_IsJustTheConvertedValue()
    {
        Assert.Equal(
            new[] { "ldc.i4.7", ToInvariantString, "call Convert::ToString", "stloc.0" },
            ILReader.MainBody("let s = \"${7}\""));
    }
}
