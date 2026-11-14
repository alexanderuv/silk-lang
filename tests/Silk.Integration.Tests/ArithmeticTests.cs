using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class ArithmeticTests
{
    [Theory]
    [InlineData("1 + 2 * 3", "7")]
    [InlineData("(1 + 2) * 3", "9")]
    [InlineData("-5 % 3", "-2")]
    [InlineData("7 / 2", "3")]
    [InlineData("-7 / 2", "-3")]
    [InlineData("-(-4)", "4")]
    [InlineData("+3", "3")]
    [InlineData("10 - 2 - 3", "5")]
    [InlineData("100 / 10 / 5", "2")]
    public void IntExpression_PrintsExpectedValue(string expression, string expected)
    {
        AssertRuns($$"""
            func Main() {
                Print({{expression}})
            }
            """, expected + "\n");
    }

    [Fact]
    public void ArithmeticOverParametersAndLocals_Runs()
    {
        AssertRuns("""
            func Sum(a: Int, b: Int): Int {
                let total = a + b * 2
                return total
            }
            func Main() {
                Print(Sum(1, 2))
            }
            """, "5\n");
    }

    [Fact]
    public void IntOverflow_WrapsAround()
    {
        AssertRuns("""
            func Main() {
                let x = 1
                Print(2147483647 + x)
            }
            """, "-2147483648\n");
    }

    [Fact]
    public void DivisionByZero_ThrowsDivideByZeroException()
    {
        var result = Run("""
            func Main() {
                let zero = 0
                Print(1 / zero)
            }
            """);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("DivideByZeroException", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("let m = -2147483648", "/")]
    [InlineData("let m = -2147483648", "%")]
    [InlineData("let m = -9223372036854775808", "/")]
    [InlineData("let m = -9223372036854775808", "%")]
    public void MinValueByMinusOne_ThrowsOverflowException(string declaration, string op)
    {
        var result = Run($$"""
            func Main() {
                {{declaration}}
                let d = -1
                Print(m {{op}} d)
            }
            """);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("OverflowException", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void DeeplyNestedExpression_Runs()
    {
        // Right-nested operands keep every left operand on the stack.
        AssertRuns("""
            func Main() {
                Print(1 + (2 + (3 + (4 + (5 + (6 + (7 + (8 + (9 + (10 + (11 + 12)))))))))))
            }
            """, "78\n");
    }
}
