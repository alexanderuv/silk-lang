namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions of a read of a smart-cast variable (runtime semantics 10.13).
/// </summary>
public sealed class EmitterSmartCastTests
{
    private static IReadOnlyList<string> Body(string function)
        => ILReader.Instructions($"open class Animal; class Dog : Animal() {{ func Bark(): Int = 1 }}; struct Point(var X: Int)\nfunc Main() {{ }}\n{function}", "F");

    [Theory]
    [InlineData("String", "Length", "callvirt String::get_Length")]
    [InlineData("Dog", "Bark()", "callvirt Bark")]
    public void ValueThatIsNotNull_IsReadAsItIs(string type, string member, string call)
        => Assert.Equal(["ldarg.0", "brfalse label", "ldarg.0", call, "br label", "ldc.i4.0", "ret"], Body($"func F(a: {type}?): Int = a != null ? a.{member} : 0"));

    [Fact]
    public void ValueOfANullableValueType_IsTakenOutWithoutABox()
        => Assert.Equal(
            ["ldarg.0", "stloc.0", "ldloca.s 0", "call Nullable<Int32>::get_HasValue", "brfalse label", "ldarga.s 0", "call Nullable<Int32>::GetValueOrDefault", "ldc.i4.1", "add", "br label", "ldc.i4.0", "ret"],
            Body("func F(a: Int?): Int = a != null ? a + 1 : 0"));

    [Fact]
    public void ObjectOfATestedType_IsCastWithoutAnotherTest()
    {
        Assert.Equal(
            ["ldarg.0", "isinst Dog", "brfalse label", "ldarg.0", "castclass Dog", "callvirt Bark", "br label", "ldc.i4.0", "ret"],
            Body("func F(a: Animal?): Int = a is Dog ? a.Bark() : 0"));
        Assert.Equal(["ldarg.0", "isinst Int32", "brfalse label", "ldarg.0", "unbox.any Int32", "br label", "ldc.i4.0", "ret"], Body("func F(a: Any): Int = a is Int ? a : 0"));
    }

    [Fact]
    public void ObjectOfATestedValueType_IsNotBoxedAgain()
    {
        Assert.Equal(["ldarg.0", "isinst Int32", "brfalse label", "ldarg.0", "br label", "ldnull", "ret"], Body("func F(a: Any): Any? = a is Int ? a : null"));
        Assert.Equal(
            ["ldarg.0", "isinst Int32", "brfalse label", "ldarg.0", "castclass IComparable", "stloc.0", "br label", "ldnull", "stloc.0", "ldloc.0", "ret"],
            Body("func F(a: Any): System.IComparable? = a is Int ? a : null"));
    }

    [Fact]
    public void ValueWithoutAnObject_IsBoxed()
        => Assert.Equal(
            ["ldarg.0", "stloc.0", "ldloca.s 0", "call Nullable<Int32>::get_HasValue", "brfalse label", "ldarga.s 0", "call Nullable<Int32>::GetValueOrDefault", "box Int32", "br label", "ldnull", "ret"],
            Body("func F(a: Int?): Any? = a != null ? a : null"));

    /// <summary>
    /// A member that the value had before the test runs on the struct in the object, or on the object, and one that only the struct has on a copy.
    /// </summary>
    [Theory]
    [InlineData("Get()", "unbox Counter", "call Get")]
    [InlineData("Both()", "callvirt Both")]
    [InlineData("Own()", "unbox.any Counter", "stloc.0", "ldloca.s 0", "call Own")]
    public void MemberOfATestedStruct_RunsWithoutAnotherBox(string member, params string[] call)
        => Assert.Equal(["ldarg.0", "isinst Counter", "brfalse label", "ldarg.0", .. call, "br label", "ldc.i4.0", "ret"], ILReader.Instructions(
            $"interface Counted {{ func Get(): Int; func Both(): Int = Get() }}; struct Counter(var N: Int) : Counted {{ override func Get(): Int = N; func Own(): Int = N }}\nfunc Main() {{ }}\nfunc F(c: Counted): Int = c is Counter ? c.{member} : 0", "F"));
}
