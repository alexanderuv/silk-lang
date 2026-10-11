using Silk.Compiler.Binding;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>when</c>, with and without a subject, compiled and executed.
/// </summary>
public class WhenTests
{
    [Fact]
    public void FizzBuzz_TheV2DoneWhenProgram_Runs()
    {
        AssertRuns("""
            func Main() {
                for i in 1...15 {
                    Print(when {
                        i % 15 == 0 -> "FizzBuzz"
                        i % 3 == 0 -> "Fizz"
                        i % 5 == 0 -> "Buzz"
                        else -> "$i"
                    })
                }
            }
            """, "1\n2\nFizz\n4\nBuzz\nFizz\n7\n8\nFizz\nBuzz\n11\nFizz\n13\n14\nFizzBuzz\n");
    }

    [Fact]
    public void WhenStatementWithoutElse_RunsOnlyAMatchingEntry()
    {
        AssertRuns("""
            func Check(x: Int) {
                when {
                    x < 0 -> Print("negative")
                    x > 100 -> Print("huge")
                }
            }
            func Main() {
                Check(-5)
                Check(50)
                Check(500)
            }
            """, "negative\nhuge\n");
    }

    [Fact]
    public void WhenStatement_RunsTheFirstMatchOnly()
    {
        AssertRuns("""
            func Main() {
                let x = 6
                when {
                    x % 2 == 0 -> Print("even")
                    x % 3 == 0 -> Print("multiple of three")
                    else -> Print("other")
                }
            }
            """, "even\n");
    }

    [Fact]
    public void WhenAsExpressionBodiedFunction_Runs()
    {
        AssertRuns("""
            func Sign(x: Int) = when {
                x < 0 -> -1
                x == 0 -> 0
                else -> 1
            }
            func Main() {
                Print(Sign(-7))
                Print(Sign(0))
                Print(Sign(3))
            }
            """, "-1\n0\n1\n");
    }

    [Fact]
    public void BlockBody_RunsItsStatementsAndYieldsItsValue()
    {
        AssertRuns("""
            func Describe(x: Int): String = when {
                x < 0 -> {
                    Print("checking negative")
                    "negative"
                }
                else -> {
                    let doubled = x * 2
                    "doubled is $doubled"
                }
            }
            func Main() {
                Print(Describe(-1))
                Print(Describe(21))
            }
            """, "checking negative\nnegative\ndoubled is 42\n");
    }

    [Fact]
    public void Conditions_ShortCircuitAtTheFirstMatch()
    {
        AssertRuns("""
            func Test(label: String, result: Bool): Bool {
                Print("testing $label")
                return result
            }
            func Main() {
                when {
                    Test("a", false) -> Print("a")
                    Test("b", true), Test("c", true) -> Print("b or c")
                    Test("d", true) -> Print("d")
                }
            }
            """, "testing a\ntesting b\nb or c\n");
    }

    [Fact]
    public void ReturningEntries_SatisfyAFunctionsReturnType()
    {
        AssertRuns("""
            func Classify(x: Int): String {
                when {
                    x < 10 -> return "small"
                    x < 100 -> { return "medium" }
                    else -> return "large"
                }
            }
            func Main() {
                Print(Classify(5))
                Print(Classify(50))
                Print(Classify(500))
            }
            """, "small\nmedium\nlarge\n");
    }

    [Fact]
    public void AssignmentInEveryEntry_IsDefinite()
    {
        AssertRuns("""
            func Main() {
                let x = 0
                let label: String
                when {
                    x < 0 -> { label = "negative" }
                    x == 0 -> { label = "zero" }
                    else -> { label = "positive" }
                }
                Print(label)
            }
            """, "zero\n");
    }

    [Fact]
    public void WhenExpressionWithoutElse_ProducesNoAssembly()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                let x = 1
                let v = when {
                    x > 0 -> "positive"
                }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(BindingDiagnostics.WhenExpressionMissingElse.Id, diagnostic.Descriptor.Id);
        Assert.Equal((3, 13), text.GetLineAndColumn(diagnostic.Span.Start));
    }
}
