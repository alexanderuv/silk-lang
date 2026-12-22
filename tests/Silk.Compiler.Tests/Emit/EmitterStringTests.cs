namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Templates and concatenation join the text of their parts with one <c>String.Concat</c>,
/// and <c>Print</c> writes the text of its value.
/// </summary>
public sealed class EmitterStringTests
{
    private const string ToInvariantString = "call CultureInfo::get_InvariantCulture";
    private const string ConvertToString = "call Convert::ToString";
    private const string Concat = "call String::Concat";

    [Fact]
    public void StringPlusInt_ConvertsTheIntThenConcatenates()
    {
        var il = ILReader.MainBody("let s = \"n=\" + 5");

        ILReader.AssertInOrder(il, "ldstr \"n=\"", "ldc.i4.5", ToInvariantString, ConvertToString, Concat);
        Assert.Single(il, Concat);
    }

    [Fact]
    public void StringPlusString_ConcatenatesWithoutConversion()
    {
        var il = ILReader.MainBody("let s = \"a\" + \"b\"");

        Assert.Single(il, Concat);
        Assert.DoesNotContain(ConvertToString, il);
    }

    [Fact]
    public void TemplateWithFewParts_UsesConcatOverload()
    {
        var il = ILReader.MainBody("let x = \"X\"\nlet s = \"a${x}b\"");

        Assert.Single(il, Concat);
        Assert.DoesNotContain("newarr String", il);
    }

    [Fact]
    public void TemplateWithManyParts_ConcatenatesAnArray()
    {
        var il = ILReader.MainBody("let x = \"X\"\nlet s = \"1$x 2$x 3$x\"");

        ILReader.AssertInOrder(il, "newarr String", Concat);
        Assert.Single(il, Concat);
    }

    [Fact]
    public void TemplateOfSingleInterpolation_IsJustTheConvertedValue()
    {
        var il = ILReader.MainBody("let s = \"${7}\"");

        Assert.Contains(ConvertToString, il);
        Assert.DoesNotContain(Concat, il);
    }

    [Fact]
    public void StringPlusBool_PicksTheKeywordThenConcatenates()
    {
        var il = ILReader.MainBody("let b = true\nlet s = \"b=\" + b");

        ILReader.AssertInOrder(il, "ldstr \"true\"", "ldstr \"false\"", Concat);
        Assert.DoesNotContain(ConvertToString, il);
    }

    [Fact]
    public void PrintOfInt_WritesItsInvariantText()
    {
        ILReader.AssertInOrder(ILReader.MainBody("Print(5)"), ToInvariantString, ConvertToString, "call Console::WriteLine");
    }

    [Fact]
    public void TemplateOfOneString_IsJustThatString()
    {
        var il = ILReader.MainBody("let t = \"x\"\nlet s = \"$t\"");

        Assert.DoesNotContain(Concat, il);
        Assert.DoesNotContain(ConvertToString, il);
    }

    [Fact]
    public void StringThatMayBeNull_IsReplacedOnlyWhenItIs()
    {
        var il = ILReader.Instructions("func F(s: String): String = \"$s\"\nfunc Main() { }", "F");

        Assert.Equal(["ldarg.0", "dup", "brtrue label", "pop", "ldstr \"null\"", "ret"], il);
    }

    [Fact]
    public void TextThatIsNotNull_IsNotTestedAgain()
    {
        var il = ILReader.MainBody("let n = 1\nPrint(\"a\" + (\"\" + n) + \"$n\" + (n > 0 ? \"b\" : \"c\"))");

        Assert.DoesNotContain("ldstr \"null\"", il);
    }

    [Fact]
    public void TextOfAnEnum_IsACallOnItsAddress()
    {
        var il = ILReader.Instructions("func F(day: DayOfWeek) { Print(day) }\nfunc Main() { }", "F");

        ILReader.AssertContainsRun(il,
            "ldarga.s 0", "ldnull", ToInvariantString, "constrained. DayOfWeek", "callvirt IFormattable::ToString", "dup", "brtrue label");
        Assert.DoesNotContain("box DayOfWeek", il);
    }

    [Fact]
    public void TextOfAny_TestsForNullAndBoolAndIFormattable()
    {
        var il = ILReader.Instructions("func F(x: Any) { Print(x) }\nfunc Main() { }", "F");

        ILReader.AssertContainsRun(il, "ldarg.0", "stloc.0", "ldloc.0", "brfalse label");
        ILReader.AssertContainsRun(il, "isinst Boolean", "brfalse label", "ldloc.0", "unbox.any Boolean", "brfalse label", "ldstr \"true\"");
        ILReader.AssertContainsRun(il, "isinst IFormattable", "brfalse label", "ldloc.0", "castclass IFormattable", "ldnull",
            ToInvariantString, "callvirt IFormattable::ToString");
        ILReader.AssertInOrder(il, "callvirt Object::ToString", "ldstr \"\"", "ldstr \"null\"", "call Console::WriteLine");
    }

    [Fact]
    public void PrintOfAConditional_BoxesNoBranch()
    {
        var il = ILReader.Instructions("func F(c: Bool) { Print(c ? 1 : \"a\")\nPrint(when { c -> 'c'; else -> c ? 2 : \"b\" }) }\nfunc Main() { }", "F");

        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("box", StringComparison.Ordinal));
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("isinst", StringComparison.Ordinal));
        Assert.Equal(3, il.Count(static instruction => instruction == ConvertToString));
    }

    [Fact]
    public void NestedConcatenation_IsOneConcat()
    {
        Assert.Single(ILReader.MainBody("let x = \"X\"\nlet s = \"a\" + (\"b\" + x)"), Concat);
    }

    [Fact]
    public void LongConcatenation_StoresEachConvertedPartInTheArray()
    {
        var il = ILReader.MainBody("let n = 2\nlet b = true\nlet s = \"a$n b$b c\"");

        ILReader.AssertContainsRun(il, "ldc.i4.5", "newarr String");
        Assert.Equal(5, il.Count(instruction => instruction == "stelem.ref"));
        ILReader.AssertInOrder(il, "ldstr \"a\"", ConvertToString, "ldstr \" b\"", "ldstr \"true\"", "ldstr \" c\"", Concat);
        Assert.Single(il, Concat);
    }

    [Fact]
    public void ConcatenationOfFourStrings_PassesThemAsArguments()
    {
        var il = ILReader.MainBody("let x = \"X\"\nlet s = \"a$x b$x\"");

        Assert.Single(il, Concat);
        Assert.DoesNotContain("newarr String", il);
    }

    [Fact]
    public void ConcatenationInsideABranchBlock_IsOneConcat()
    {
        Assert.Single(ILReader.MainBody("let n = 2\nlet s = \"x\" + when { else -> { \"a$n\" } }"), Concat);
    }
}
