namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// A method's <c>maxstack</c> is the peak stack depth of the instructions emitted for it.
/// </summary>
/// <remarks>
/// Each function stores its value in a local before returning it. A method with locals
/// gets a fat header, which records <c>maxstack</c>; a tiny header always implies 8.
/// </remarks>
public sealed class EmitterMaxStackTests
{
    [Fact]
    public void Constant_NeedsOneSlot()
    {
        Assert.Equal(1, MaxStackOf("(): Int", "1"));
    }

    [Fact]
    public void LeftNestedBinary_HoldsTwoOperandsAtATime()
    {
        // a b add c add d add
        Assert.Equal(2, MaxStackOf("(a: Int, b: Int, c: Int, d: Int): Int", "a + b + c + d"));
    }

    [Fact]
    public void RightNestedBinary_HoldsEveryPendingLeftOperand()
    {
        // a b c d add add add
        Assert.Equal(4, MaxStackOf("(a: Int, b: Int, c: Int, d: Int): Int", "a + (b + (c + d))"));
    }

    [Fact]
    public void Call_HoldsEveryArgument()
    {
        Assert.Equal(3, MaxStackOf("(): Int", "G(1, 2, 3)"));
    }

    [Fact]
    public void StringTemplate_HoldsEarlierPartsWhileConvertingALaterOne()
    {
        // "n=" n InvariantCulture, then Convert.ToString, "!" and Concat
        Assert.Equal(3, MaxStackOf("(n: Int): String", "\"n=${n}!\""));
    }

    [Fact]
    public void LongStringTemplate_HoldsTheArrayItsCopyAndTheIndexBelowEachPart()
    {
        // array dup index n InvariantCulture
        Assert.Equal(5, MaxStackOf("(n: Int): String", "\"1${n}2${n}3\""));
    }

    [Fact]
    public void ReturnNestedInAnExpression_DropsTheValuesBelowIt()
    {
        // 100 c, then brfalse; pop -1 ret | 1 add
        Assert.Equal(2, MaxStackOf("(c: Bool): Int", "100 + if c { return -1 } else { 1 }"));
    }

    [Fact]
    public void UnreachableCode_IsCounted()
    {
        // c brfalse 1 ret | 1 2 3 4 5 call call stloc | 2 ret
        Assert.Equal(5, ILReader.MaxStack("""
            func G(a: Int, b: Int, c: Int): Int = a
            func F(c: Bool): Int {
                if c {
                    if true {
                        return 1
                    }
                    let x = G(1, 2, G(3, 4, 5))
                }
                return 2
            }
            func Main() { }
            """, "F"));
    }

    [Fact]
    public void Loop_NeedsNoMoreThanItsDeepestExpression()
    {
        Assert.Equal(2, ILReader.MaxStack("""
            func Main() {
                var i = 0
                while i < 10 { i = i + 1 }
            }
            """));
    }

    /// <summary>
    /// The <c>maxstack</c> of a function <c>F</c> with signature <paramref name="signature"/>
    /// that returns <paramref name="value"/>, which may call <c>G(a, b, c)</c>.
    /// </summary>
    private static int MaxStackOf(string signature, string value) => ILReader.MaxStack($$"""
        func G(a: Int, b: Int, c: Int): Int = a
        func F{{signature}} {
            let result = {{value}}
            return result
        }
        func Main() { }
        """, "F");
}
