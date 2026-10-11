using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public class StringTests
{
    [Fact]
    public void Template_InterpolatesIdentifiersAndExpressions()
    {
        AssertRuns("""
            func Main() {
                let name = "Silk"
                Print("Hello, $name! ${1 + 2} ${1 < 2}")
            }
            """, "Hello, Silk! 3 true\n");
    }

    [Theory]
    [InlineData("\"n=\" + 5", "n=5")]
    [InlineData("\"ok=\" + true", "ok=true")]
    [InlineData("\"a\" + \"b\"", "ab")]
    [InlineData("\"a\" + 1 + 2", "a12")]
    [InlineData("\"a\" + (1 + 2)", "a3")]
    [InlineData("\"neg=\" + -4", "neg=-4")]
    public void Concatenation_ConvertsTheRightOperand(string expression, string expected)
    {
        AssertRuns($$"""
            func Main() {
                Print({{expression}})
            }
            """, expected + "\n");
    }

    [Fact]
    public void PrintTemplateAndConcatenation_AgreeOnEveryValue()
    {
        AssertRuns("""
            func Main() {
                let b = false
                let n = -12
                Print(b)
                Print("$b")
                Print("" + b)
                Print(n)
                Print("$n")
                Print("" + n)
            }
            """, "false\nfalse\nfalse\n-12\n-12\n-12\n");
    }

    [Fact]
    public void TemplateEdgeCases_Run()
    {
        AssertRuns("""
            func Main() {
                let x = 1
                Print("")
                Print("${x}")
                Print("$x$x$x$x$x$x")
                Print("cost: $5 and \$x")
                Print("${"inner $x"}!")
            }
            """, "\n1\n111111\ncost: $5 and $x\ninner 1!\n");
    }

    [Fact]
    public void RawStringTemplate_InterpolatesWithoutProcessingEscapes()
    {
        AssertRuns("""
            func Main() {
                let name = "Silk"
                Print(\"\"\"Hi $name, ${1 + 1}\n"quoted" ${"$"}name\"\"\")
            }
            """.Replace("\\\"", "\""), "Hi Silk, 2\\n\"quoted\" $name\n");
    }

    [Fact]
    public void RawStringTemplate_CanSpanLines()
    {
        AssertRuns("func Main() {\n    let n = 2\n    Print(\"\"\"a\n$n\nb\"\"\")\n}\n", "a\n2\nb\n");
    }

    [Fact]
    public void StringBuiltAtRunTime_EqualsLiteral()
    {
        // Concatenation creates a new string object, so this checks value equality.
        AssertRuns("""
            func Main() {
                let n = 1
                let built = "a" + n
                Print(built == "a1")
                Print("${n}b" != "1b")
            }
            """, "true\nfalse\n");
    }
}
