namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// A call whose named arguments are out of parameter order evaluates them in source
/// order, spilling to locals the values that would otherwise run too late.
/// </summary>
public sealed class EmitterNamedArgumentTests
{
    private const string Functions = """
        func Pair(first: Int, second: Int): Int = first - second
        func X(): Int = 1
        func Y(): Int = 2

        """;

    [Fact]
    public void ReorderedArguments_SpillTheEarlierValue_ThenPassBothInParameterOrder()
    {
        var il = ILReader.Instructions(Functions + """
            func Main() {
                Pair(second: X(), first: Y())
            }
            """);

        var spill = Assert.Single(il, IsStore);
        ILReader.AssertInOrder(il, "call X", spill, "call Y", "ld" + spill[2..], "call Pair");
    }

    [Fact]
    public void ReorderedLiteral_IsPassedInPlace()
    {
        var il = ILReader.Instructions(Functions + """
            func Main() {
                Pair(second: 2, first: Y())
            }
            """);

        Assert.DoesNotContain(il, IsStore);
        ILReader.AssertInOrder(il, "call Y", "ldc.i4.2", "call Pair");
    }

    [Fact]
    public void ReorderedArguments_LeavingADefault_SpillThenCallTheStub()
    {
        var il = ILReader.Instructions(Functions + """
            func Three(a: Int, b: Int, c: Int = 3): Int = a + b + c
            func Main() {
                Three(b: X(), a: Y())
            }
            """);

        var spill = Assert.Single(il, IsStore);
        ILReader.AssertInOrder(il, "call X", spill, "call Y", "ld" + spill[2..], "call Three$default");
    }

    private static bool IsStore(string instruction) => instruction.StartsWith("stloc", StringComparison.Ordinal);
}
