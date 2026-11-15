namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Templates and concatenation join the text of their parts with one <c>String.Concat</c>,
/// and <c>Print</c> writes the text of its value.
/// </summary>
public sealed class EmitterStringTests
{
    private const string ToInvariantString = "call CultureInfo::get_InvariantCulture";

    [Fact]
    public void StringPlusInt_ConvertsTheIntThenConcatenates()
    {
        Assert.Equal(
            ["ldstr \"n=\"", "ldc.i4.5", ToInvariantString, "call Convert::ToString", "call String::Concat", "stloc.0"],
            ILReader.MainBody("let s = \"n=\" + 5"));
    }

    [Fact]
    public void StringPlusString_ConcatenatesWithoutConversion()
    {
        Assert.Equal(
            ["ldstr \"a\"", "ldstr \"b\"", "call String::Concat", "stloc.0"],
            ILReader.MainBody("let s = \"a\" + \"b\""));
    }

    [Fact]
    public void TemplateWithFewParts_UsesConcatOverload()
    {
        Assert.Equal(
            ["ldstr \"a\"", "ldloc.0", "ldstr \"b\"", "call String::Concat", "stloc.1"],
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
            ["ldc.i4.7", ToInvariantString, "call Convert::ToString", "stloc.0"],
            ILReader.MainBody("let s = \"${7}\""));
    }

    [Fact]
    public void StringPlusBool_PicksTheKeywordThenConcatenates()
    {
        Assert.Equal(
            ["ldstr \"b=\"", "ldloc.0", "brfalse label", "ldstr \"true\"", "br label", "ldstr \"false\"", "call String::Concat", "stloc.1"],
            ILReader.MainBody("let b = true\nlet s = \"b=\" + b").Skip(2));
    }

    [Fact]
    public void PrintOfInt_WritesItsInvariantText()
    {
        Assert.Equal(
            ["ldc.i4.5", ToInvariantString, "call Convert::ToString", "call Console::WriteLine"],
            ILReader.MainBody("Print(5)"));
    }

    [Fact]
    public void TemplateOfOneString_IsJustThatString()
    {
        Assert.Equal(
            ["ldloc.0", "stloc.1"],
            ILReader.MainBody("let t = \"x\"\nlet s = \"$t\"").Skip(2));
    }

    [Fact]
    public void NestedConcatenation_IsOneConcat()
    {
        Assert.Equal(
            ["ldstr \"a\"", "ldstr \"b\"", "ldloc.0", "call String::Concat", "stloc.1"],
            ILReader.MainBody("let x = \"X\"\nlet s = \"a\" + (\"b\" + x)").Skip(2));
    }

    [Fact]
    public void LongConcatenation_StoresEachConvertedPartInTheArray()
    {
        Assert.Equal(
            [
                "ldc.i4.5", "newarr String",
                "dup", "ldc.i4.0", "ldstr \"a\"", "stelem.ref",
                "dup", "ldc.i4.1", "ldloc.0", ToInvariantString, "call Convert::ToString", "stelem.ref",
                "dup", "ldc.i4.2", "ldstr \" b\"", "stelem.ref",
                "dup", "ldc.i4.3", "ldloc.1", "brfalse label", "ldstr \"true\"", "br label", "ldstr \"false\"", "stelem.ref",
                "dup", "ldc.i4.4", "ldstr \" c\"", "stelem.ref",
                "call String::Concat", "stloc.2",
            ],
            ILReader.MainBody("let n = 2\nlet b = true\nlet s = \"a$n b$b c\"").Skip(4));
    }

    [Fact]
    public void ConcatenationOfFourStrings_PassesThemAsArguments()
    {
        Assert.Equal(
            ["ldstr \"a\"", "ldloc.0", "ldstr \" b\"", "ldloc.0", "call String::Concat", "stloc.1"],
            ILReader.MainBody("let x = \"X\"\nlet s = \"a$x b$x\"").Skip(2));
    }

    [Fact]
    public void ConcatenationInsideABranchBlock_IsOneConcat()
    {
        Assert.Single(
            ILReader.MainBody("let n = 2\nlet s = \"x\" + when { else -> { \"a$n\" } }"),
            instruction => instruction == "call String::Concat");
    }
}
