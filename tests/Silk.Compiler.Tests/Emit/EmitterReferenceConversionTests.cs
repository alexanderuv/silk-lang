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

    /// <summary>
    /// Every branch, also of a <c>when</c> and of a nested conditional, stores its object in a local of the interface.
    /// </summary>
    [Fact]
    public void ObjectsOfClassesOfTheProgram_MeetInALocalOfTheirInterface()
    {
        const string Types = "interface Shape { }; class Rect : Shape { }; class Circle : Shape { }; class Dot : Shape { }\nfunc Main() { }\n";

        foreach (var value in (string[])["c ? r : o", "if c { r } else { o }", "when { c -> r; else -> o }"])
        {
            Assert.Equal(
                ["ldarg.0", "brfalse label", "ldarg.1", "stloc.0", "br label", "ldarg.2", "stloc.0", "ldloc.0", "ret"],
                ILReader.Instructions($"{Types}func F(c: Bool, r: Rect, o: Circle): Shape = {value}", "F"));
        }

        var nested = ILReader.Instructions($"{Types}func F(c: Bool, r: Rect, o: Circle, d: Dot): Shape = c ? r : c ? o : d", "F");
        ILReader.AssertInOrder(nested, "ldarg.1", "stloc.0", "ldarg.2", "stloc.1", "ldarg.3", "stloc.1", "ldloc.1", "stloc.0", "ldloc.0", "ret");
    }

    [Fact]
    public void StructOfTheProgram_IsBoxedBeforeItMeetsAClass()
        => Assert.Equal(
            ["ldarg.0", "brfalse label", "ldarg.1", "stloc.0", "br label", "ldarg.2", "box Dot", "stloc.0", "ldloc.0", "ret"],
            ILReader.Instructions(
                "interface Shape { }; class Rect : Shape { }; struct Dot(let X: Int) : Shape\nfunc Main() { }\nfunc F(c: Bool, r: Rect, d: Dot): Shape = c ? r : d", "F"));

    /// <summary>IL verification finds the base class that two classes share, so their objects can stay on the stack.</summary>
    [Fact]
    public void ObjectsOfClassesOfTheProgram_MeetOnTheStackAsTheirBaseClass()
        => Assert.Equal(
            ["ldarg.0", "brfalse label", "ldarg.1", "br label", "ldarg.2", "ret"],
            ILReader.Instructions(
                "open class Animal; class Dog : Animal(); class Cat : Animal()\nfunc Main() { }\nfunc F(c: Bool, d: Dog, k: Cat): Animal = c ? d : k", "F"));

    /// <summary>
    /// <c>==</c> uses the comparer of the wider type and passes the operands in their order, and <c>===</c> converts nothing.
    /// </summary>
    [Theory]
    [InlineData("Dog", "Animal", "Animal")]
    [InlineData("Animal", "Dog", "Animal")]
    [InlineData("Dog", "Named", "Named")]
    [InlineData("Named", "Dog", "Named")]
    public void ComparisonOfRelatedObjects_UsesTheWiderType(string left, string right, string wider)
    {
        Assert.Equal(
            [$"call EqualityComparer<{wider}>::get_Default", "ldarg.0", "ldarg.1", $"callvirt EqualityComparer<{wider}>::Equals", "ret"],
            Compare("=="));
        Assert.Equal(["ldarg.0", "ldarg.1", "ceq", "ret"], Compare("==="));

        IReadOnlyList<string> Compare(string op) => ILReader.Instructions(
            $"interface Named {{ }}; open class Animal : Named; class Dog : Animal()\nfunc Main() {{ }}\nfunc F(a: {left}, b: {right}): Bool = a {op} b", "F");
    }

    private static IReadOnlyList<string> Body(string from, string to)
        => ILReader.Instructions($"func F(a: {from}): {to} = a\nfunc Main() {{ }}", "F");
}
