namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions of conversions to <c>Any</c>, base classes and interfaces, and of
/// <c>NInt</c> and <c>NUInt</c>.
/// </summary>
public sealed class EmitterReferenceConversionTests
{
    [Theory]
    [InlineData("Int", "Any", "Int32")]
    [InlineData("Bool", "Any", "Boolean")]
    [InlineData("Int", "IComparable", "Int32")]
    [InlineData("DayOfWeek", "Enum", "DayOfWeek")]
    [InlineData("NInt", "Any", "IntPtr")]
    [InlineData("Guid", "IFormattable", "Guid")]
    public void ValueType_IsBoxedAsItsOwnType(string from, string to, string boxed)
        => Assert.Equal(["ldarg.0", $"box {boxed}", "ret"], Body(from, to));

    [Theory]
    [InlineData("String", "Any")]
    [InlineData("String", "IComparable")]
    [InlineData("System.IO.MemoryStream", "System.IO.Stream")]
    [InlineData("Enum", "Any")]
    public void Object_IsUsedAsItIs(string from, string to)
        => Assert.Equal(["ldarg.0", "ret"], Body(from, to));

    [Fact]
    public void Print_CallsWriteLine_WithoutBoxing()
    {
        var il = ILReader.MainBody("Print(5)");

        ILReader.AssertInOrder(il, "ldc.i4.5", "call CultureInfo::get_InvariantCulture", "call Convert::ToString", "call Console::WriteLine");
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("box", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("NInt", "conv.i8")]
    [InlineData("NUInt", "conv.u8")]
    public void TextOfANativeInteger_IsThatOf64Bits(string type, string conversion)
    {
        var il = ILReader.Instructions($"func F(n: {type}) {{ Print(n) }}\nfunc Main() {{ }}", "F");

        ILReader.AssertContainsRun(il, "ldarg.0", conversion, "call CultureInfo::get_InvariantCulture", "call Convert::ToString");
    }

    [Fact]
    public void EqualityOfNativeIntegers_ComparesThem()
    {
        var il = ILReader.Instructions("func F(a: NInt, b: NInt): Bool = a == b\nfunc Main() { }", "F");

        Assert.Equal(["ldarg.0", "ldarg.1", "ceq", "ret"], il);
    }

    [Fact]
    public void OmittedNativeInteger_IsPassedAsZero()
    {
        var il = ILReader.Instructions("func F(a: NInt = NInt(1), b: NUInt = NUInt.Zero, c: Any = 1) { }\nfunc Main() { F() }");

        ILReader.AssertContainsRun(il, "ldc.i4.0", "conv.i", "ldc.i4.0", "conv.u", "ldnull", "ldc.i4.7", "call F$default");
    }

    [Fact]
    public void BranchesOfAnInterface_MeetInALocal()
    {
        var il = ILReader.Instructions("func F(c: Bool): IComparable = c ? 1 : \"a\"\nfunc Main() { }", "F");

        ILReader.AssertContainsRun(il, "box Int32", "stloc.0");
        ILReader.AssertContainsRun(il, "ldstr \"a\"", "stloc.0", "ldloc.0", "ret");
    }

    [Fact]
    public void BranchesOfAny_MeetOnTheStack()
    {
        var il = ILReader.Instructions("func F(c: Bool): Any = c ? 1 : \"a\"\nfunc Main() { }", "F");

        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("stloc", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> Body(string from, string to)
        => ILReader.Instructions($"func F(a: {from}): {to} = a\nfunc Main() {{ }}", "F");
}
