using System.Globalization;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class FloatAndCharTests
{
    [Theory]
    [InlineData("1.5 + 2.25", "3.75")]
    [InlineData("3.0f * 2.0f", "6")]
    [InlineData("1.5e3", "1500")]
    [InlineData("-0.5", "-0.5")]
    [InlineData("0.1 + 0.2", "0.30000000000000004")]
    [InlineData("1.0f / 3.0f", "0.33333334")]
    [InlineData("7.5 % 2.0", "1.5")]
    [InlineData("-(2.5)", "-2.5")]
    [InlineData("10.0 / 4.0", "2.5")]
    [InlineData("1.5 < 2.5", "true")]
    [InlineData("2.5 <= 2.5", "true")]
    [InlineData("1.5f == 1.5f", "true")]
    [InlineData("1.0 / 0.0", "Infinity")]
    public async Task FloatingPointExpression_PrintsShortestRoundTripText(string expression, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                Print({{expression}})
            }
            """, expected + "\n");
    }

    [Fact]
    public async Task FloatingPointText_DoesNotDependOnCulture()
    {
        var result = await RunAsync("""
            func Main() {
                let d = 1.5 + 2.25
                Print(d)
                Print("d=$d")
                Print("d=" + d)
                Print(-1234.5f)
            }
            """, CultureInfo.GetCultureInfo("de-DE"));

        Assert.Null(result.Exception);
        Assert.Equal("3.75\nd=3.75\nd=3.75\n-1234.5\n", result.Output);
    }

    [Fact]
    public async Task NaN_ComparesFalseAndIsUnequalToItself()
    {
        await AssertRunsAsync("""
            func Main() {
                let zero = 0.0
                let nan = zero / zero
                Print(nan)
                Print(nan < 1.0)
                Print(nan <= 1.0)
                Print(nan >= 1.0)
                Print(nan == nan)
                Print(nan != nan)
            }
            """, "NaN\nfalse\nfalse\nfalse\nfalse\ntrue\n");
    }

    [Fact]
    public async Task FloatingPointMutation_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                var d = 1.5
                d++
                d *= 2.0
                d -= 0.5
                Print(d)
                var f = 0.5f
                f--
                Print(f)
            }
            """, "4.5\n-0.5\n");
    }

    [Fact]
    public async Task FloatingPointParametersAndReturns_Run()
    {
        await AssertRunsAsync("""
            func Half(x: Double): Double = x / 2.0
            func Third(x: Float): Float {
                return x / 3.0f
            }
            func Main() {
                Print(Half(5.0))
                Print(Third(1.5f))
            }
            """, "2.5\n0.5\n");
    }

    [Fact]
    public async Task Chars_PrintAsThemselvesAndCompare()
    {
        var bs = "\\";
        await AssertRunsAsync($$"""
            func Main() {
                Print('A')
                Print('{{bs}}u0041')
                Print("Hi")
                Print('a' < 'b')
                Print('b' <= 'a')
                Print('x' == 'x')
                let c = 'Z'
                Print("c=$c")
                Print("c=" + c)
                Print("{{bs}}u0048{{bs}}u0069")
            }
            """, "A\nA\nHi\ntrue\nfalse\ntrue\nc=Z\nc=Z\nHi\n");
    }

    [Theory]
    [InlineData("c == 97", "false")]
    [InlineData("c != 97", "true")]
    [InlineData("c < 98", "false")]
    [InlineData("c <= 99", "true")]
    [InlineData("c > 98", "true")]
    [InlineData("c >= 100", "false")]
    [InlineData("99 == c", "true")]
    [InlineData("99 != c", "false")]
    [InlineData("98 < c", "true")]
    [InlineData("100 <= c", "false")]
    [InlineData("100 > c", "true")]
    [InlineData("98 >= c", "false")]
    [InlineData("c == 99L", "true")]
    [InlineData("c != 99L", "false")]
    [InlineData("c < 5000000000L", "true")]
    [InlineData("c <= 98L", "false")]
    [InlineData("c > 99L", "false")]
    [InlineData("c >= 99L", "true")]
    [InlineData("99L == c", "true")]
    [InlineData("97L != c", "true")]
    [InlineData("99L < c", "false")]
    [InlineData("99L <= c", "true")]
    [InlineData("5000000000L > c", "true")]
    [InlineData("98L >= c", "false")]
    [InlineData("-1 < c", "true")]
    [InlineData("n == c", "true")]
    [InlineData("c >= n", "true")]
    // The code unit is not negative, however high it is.
    [InlineData("high > 0", "true")]
    [InlineData("high == 65535", "true")]
    [InlineData("high == 65535L", "true")]
    [InlineData("high > -1L", "true")]
    public async Task CharNextToAnInteger_ComparesItsCodeUnit(string expression, string expected)
    {
        // The comparison is a value in the first use and a branch in the second.
        await AssertRunsAsync($$"""
            func Main() {
                let c = 'c'
                let n = 99
                let high = '\uFFFF'
                Print({{expression}})
                if {{expression}} { Print("then") } else { Print("else") }
            }
            """, $"{expected}\n{(expected == "true" ? "then" : "else")}\n");
    }

    [Theory]
    [InlineData("'c'", "in 97...122", true)]
    [InlineData("'z'", "in 97..<122", false)]
    [InlineData("'C'", "!in 97...122", true)]
    [InlineData("'c'", "in 97L...122L", true)]
    [InlineData("'\\uFFFF'", "in 0...65535", true)]
    [InlineData("'c'", "99", true)]
    [InlineData("'c'", "1, 99L", true)]
    [InlineData("'c'", "100", false)]
    [InlineData("99", "'c'", true)]
    [InlineData("99L", "'c'", true)]
    [InlineData("98", "'c'", false)]
    public async Task WhenOnACharOrAnInteger_ComparesTheCodeUnit(string subject, string condition, bool matches)
    {
        await AssertRunsAsync($$"""
            func Main() {
                let subject = {{subject}}
                when subject {
                    {{condition}} -> Print("match")
                    else -> Print("other")
                }
            }
            """, matches ? "match\n" : "other\n");
    }
}
