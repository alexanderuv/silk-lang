using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class ComparisonTests
{
    [Theory]
    [InlineData("1 < 2 && !false", "true")]
    [InlineData("1 < 2", "true")]
    [InlineData("2 < 1", "false")]
    [InlineData("2 < 2", "false")]
    [InlineData("1 <= 2", "true")]
    [InlineData("2 <= 2", "true")]
    [InlineData("3 <= 2", "false")]
    [InlineData("2 > 1", "true")]
    [InlineData("1 > 2", "false")]
    [InlineData("2 >= 2", "true")]
    [InlineData("1 >= 2", "false")]
    [InlineData("-1 < 0", "true")]
    [InlineData("3 == 3", "true")]
    [InlineData("3 == 4", "false")]
    [InlineData("3 != 4", "true")]
    [InlineData("3 != 3", "false")]
    [InlineData("true == true", "true")]
    [InlineData("true != true", "false")]
    [InlineData("\"a\" == \"a\"", "true")]
    [InlineData("\"a\" == \"b\"", "false")]
    [InlineData("\"a\" != \"b\"", "true")]
    [InlineData("true && false", "false")]
    [InlineData("true && true", "true")]
    [InlineData("false || true", "true")]
    [InlineData("false || false", "false")]
    [InlineData("!true", "false")]
    [InlineData("!!false", "false")]
    [InlineData("1 + 1 == 2 || 1 / 0 == 1", "true")]
    public async Task Expression_PrintsExpectedBool(string expression, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                Print({{expression}})
            }
            """, expected + "\n");
    }

    [Fact]
    public async Task StringEquality_ComparesValues()
    {
        await AssertRunsAsync("""
            func IsSilk(name: String): Bool = name == "Silk"
            func Main() {
                Print(IsSilk("Silk"))
                Print(IsSilk("silk"))
            }
            """, "true\nfalse\n");
    }

    [Fact]
    public async Task LogicalOperators_ShortCircuit()
    {
        await AssertRunsAsync("""
            func Side(): Bool {
                Print("side")
                return true
            }
            func Main() {
                Print(false && Side())
                Print(true || Side())
                Print(true && Side())
                Print(false || Side())
            }
            """, "false\ntrue\nside\ntrue\nside\ntrue\n");
    }
}
