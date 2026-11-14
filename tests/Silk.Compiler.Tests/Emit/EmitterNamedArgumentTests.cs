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

        Assert.Equal(["call X", "stloc.0", "call Y", "ldloc.0", "call Pair", "pop", "ret"], il);
    }

    [Fact]
    public void ReorderedLiteral_IsPassedInPlace()
    {
        var il = ILReader.Instructions(Functions + """
            func Main() {
                Pair(second: 2, first: Y())
            }
            """);

        Assert.Equal(["call Y", "ldc.i4.2", "call Pair", "pop", "ret"], il);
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

        Assert.Equal(["call X", "stloc.0", "call Y", "ldloc.0", "ldc.i4.0", "ldc.i4.4", "call Three$default", "pop", "ret"], il);
    }
}
