using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class IntegerTypeTests
{
    [Fact]
    public async Task V1DoneWhenProgram_PrintsExpectedOutput()
    {
        await AssertRunsAsync("""
            func Sum(a: Int, b: Int): Int {
                let total = a + b * 2
                return total
            }

            func Main() {
                let x: Long = 3_000_000_000L
                Print("sum=${Sum(1, 2)} big=$x neg=${-5 % 3} ok=${1 < 2 && !false}")
            }
            """, "sum=5 big=3000000000 neg=-2 ok=true\n");
    }

    /// <summary>
    /// Declares the boundary values of each integer type and checks printing,
    /// interpolation, concatenation, arithmetic, comparison and wrap-around.
    /// <paramref name="maxExpression"/> computes the maximum where it cannot be
    /// written as a literal; <paramref name="maxMinusOne"/> is the arithmetic result
    /// (narrow types compute in Int).
    /// </summary>
    [Theory]
    [InlineData("Int8", "-128", "127", "127", "126")]
    [InlineData("Int16", "-32768", "32767", "32767", "32766")]
    [InlineData("Int", "-2147483648", "2147483647", "2147483647", "2147483646")]
    [InlineData("Int32", "-2147483648", "2147483647", "2147483647", "2147483646")]
    [InlineData("Long", "-9223372036854775808", "9223372036854775807", "9223372036854775807", "9223372036854775806")]
    [InlineData("UInt8", "0", "255", "255", "254")]
    [InlineData("Byte", "0", "255", "255", "254")]
    [InlineData("UInt16", "0", "65535", "65535", "65534")]
    [InlineData("UInt32", "0", "4294967295", "4294967295", "4294967294")]
    [InlineData("UInt64", "0", "half * 2 + 1", "18446744073709551615", "18446744073709551614")]
    public async Task IntegerType_BoundaryValues(string type, string minExpression, string maxExpression, string max, string maxMinusOne)
    {
        var expectedMin = minExpression;

        await AssertRunsAsync($$"""
            func Main() {
                let half: UInt64 = 9223372036854775807
                let lo: {{type}} = {{minExpression}}
                let hi: {{type}} = {{maxExpression}}
                Print(lo)
                Print("hi=$hi")
                Print("lo=" + lo)
                Print(hi - 1)
                Print(lo < hi)
                Print(hi == hi)
                Print(hi != lo)
                var x: {{type}} = hi
                x++
                Print(x == lo)
                x--
                Print(x == hi)
            }
            """, $"{expectedMin}\nhi={max}\nlo={expectedMin}\n{maxMinusOne}\ntrue\ntrue\ntrue\ntrue\ntrue\n");
    }

    [Fact]
    public async Task ByteArithmetic_ProducesInt()
    {
        await AssertRunsAsync("""
            func Main() {
                let b: Byte = 200
                let c = b + b
                let i: Int = c
                Print(i)
                Print(b * 1000)
                Print(b - 300)
            }
            """, "400\n200000\n-100\n");
    }

    [Fact]
    public async Task ByteIncrement_WrapsAround()
    {
        await AssertRunsAsync("""
            func Main() {
                var b: Byte = 255
                b++
                Print(b)
                var s: Int8 = -128
                s--
                Print(s)
            }
            """, "0\n127\n");
    }

    [Fact]
    public async Task UnsignedOperations_TreatValuesAboveTheSignedMaximumAsLarge()
    {
        await AssertRunsAsync("""
            func Main() {
                let a: UInt32 = 4000000000
                let b: UInt32 = 3
                Print(a / b)
                Print(a % b)
                Print(a > b)
                Print(b < a)
                Print(b <= a)
                Print(a >= b)
                let m: UInt32 = 4294967295
                Print(m + 1)
                let half: UInt64 = 9223372036854775807
                let big = half + 2
                Print(big)
                Print(big / 2)
                Print(big > half)
            }
            """, "1333333333\n1\ntrue\ntrue\ntrue\ntrue\n0\n9223372036854775809\n4611686018427387904\ntrue\n");
    }

    [Fact]
    public async Task IntegerParametersAndReturns_Run()
    {
        await AssertRunsAsync("""
            func Twice(b: Byte): Int = b * 2
            func Widest(): UInt64 = 18
            func Small(): Int16 {
                return -300
            }
            func Main() {
                Print(Twice(200))
                Print(Widest())
                Print(Small())
            }
            """, "400\n18\n-300\n");
    }

    [Fact]
    public async Task LiteralTyping_FollowsRule51()
    {
        await AssertRunsAsync("""
            func Main() {
                Print(3000000000)
                Print(-2147483648)
                Print(0xFFFFFFFF)
                Print(1_000_000)
                Print(0b1010)
            }
            """, "3000000000\n-2147483648\n4294967295\n1000000\n10\n");
    }

    [Fact]
    public async Task NarrowTypes_CompareInInt()
    {
        await AssertRunsAsync("""
            func Main() {
                let a: Int8 = -1
                let c: Int16 = 300
                let b: Byte = 255
                Print(a < c)
                Print(b == 255)
                let s: UInt16 = 1
                let u: UInt32 = 1
                Print(s == 1)
                Print(u + 1)
            }
            """, "true\ntrue\ntrue\n2\n");
    }

    [Fact]
    public void LiteralAboveLongMaximum_FailsWithOutOfRangeDiagnostic()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Main() {
                let x = 18446744073709551615
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Integer literal '18446744073709551615' is out of range for type 'Long'", diagnostic.Message);
        Assert.Equal((2, 13), source.GetLineAndColumn(diagnostic.Span.Start));
    }
}
