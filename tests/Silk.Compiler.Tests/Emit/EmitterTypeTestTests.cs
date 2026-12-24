namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions of type tests and casts (runtime semantics 10.13).
/// </summary>
public sealed class EmitterTypeTestTests
{
    private const string Types = "open class Animal; class Dog : Animal(); interface Loud { }; struct Point(var X: Int)\nfunc Main() { }\n";

    private static IReadOnlyList<string> Body(string function) => ILReader.Instructions($"{Types}{function}", "F");

    [Theory]
    [InlineData("Any", "Dog", "Dog")]
    [InlineData("Animal", "Loud", "Loud")]
    [InlineData("Any", "Point", "Point")]
    [InlineData("Any", "Int", "Int32")]
    [InlineData("Any", "String", "String")]
    public void Test_IsIsinst(string from, string to, string tested)
    {
        Assert.Equal(["ldarg.0", $"isinst {tested}", "ldnull", "cgt.un", "ret"], Body($"func F(a: {from}): Bool = a is {to}"));
        Assert.Equal(["ldarg.0", $"isinst {tested}", "ldnull", "cgt.un", "ldc.i4.0", "ceq", "ret"], Body($"func F(a: {from}): Bool = a !is {to}"));
    }

    [Fact]
    public void TestOfAValue_BoxesIt()
        => Assert.Equal(["ldarg.0", "box Int32", "isinst Int32", "ldnull", "cgt.un", "ret"], Body("func F(a: Int): Bool = a is Int"));

    /// <summary><c>castclass</c> lets null through, so a call on the object fails for null first.</summary>
    [Theory]
    [InlineData("Any", "Dog")]
    [InlineData("Any", "String")]
    [InlineData("Animal", "Loud")]
    [InlineData("Dog", "Animal")]
    public void CastToAReferenceType_IsCastclassAfterANullTest(string from, string to)
        => Assert.Equal(["ldarg.0", "dup", "callvirt Object::GetType", "pop", $"castclass {to}", "ret"], Body($"func F(a: {from}): {to} = a as {to}"));

    [Fact]
    public void CastOfAnObjectToAny_OnlyTestsForNull()
        => Assert.Equal(["ldarg.0", "dup", "callvirt Object::GetType", "pop", "ret"], Body("func F(a: Animal): Any = a as Any"));

    [Theory]
    [InlineData("Point", "Point")]
    [InlineData("Double", "Double")]
    [InlineData("Bool", "Boolean")]
    [InlineData("System.Guid", "Guid")]
    public void CastToAValueType_IsUnboxAny(string to, string unboxed)
        => Assert.Equal(["ldarg.0", $"unbox.any {unboxed}", "ret"], Body($"func F(a: Any): {to} = a as {to}"));

    /// <summary>
    /// <c>unbox.any</c> takes a boxed enum for its underlying integer type, and the reverse, so <c>isinst</c> comes first.
    /// </summary>
    [Theory]
    [InlineData("Int", "Int32")]
    [InlineData("UInt8", "Byte")]
    [InlineData("NInt", "IntPtr")]
    [InlineData("System.DayOfWeek", "DayOfWeek")]
    public void CastToAnIntegerOrEnum_TestsTheObjectFirst(string to, string unboxed)
        => Assert.Equal(
            ["ldarg.0", "dup", $"isinst {unboxed}", "brtrue label", $"castclass {unboxed}", $"unbox.any {unboxed}", "ret"],
            Body($"func F(a: Any): {to} = a as {to}"));

    [Fact]
    public void CastOfAValue_CopiesOrBoxesIt()
    {
        Assert.Equal(["ldarg.0", "ret"], Body("func F(a: Int): Int = a as Int"));
        Assert.Equal(["ldarg.0", "box Int32", "ret"], Body("func F(a: Int): Any = a as Any"));
    }
}
