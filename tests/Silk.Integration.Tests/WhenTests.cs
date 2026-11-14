using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>when</c>, with and without a subject, compiled and executed.
/// </summary>
public sealed class WhenTests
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

    // ---- With a subject ----

    [Fact]
    public void SubjectTicketExample_Runs()
    {
        AssertRuns("""
            func Size(n: Int): String = when n {
                0 -> "none"
                1, 2, 3 -> "few"
                in 4..<10 -> "some"
                else -> "many"
            }

            func Main() {
                Print(Size(0)); Print(Size(2)); Print(Size(7)); Print(Size(42))
                let flag = true
                Print(when flag { true -> "yes"; false -> "no" })
            }
            """, "none\nfew\nsome\nmany\nyes\n");
    }

    [Theory]
    [InlineData(4, "in")]
    [InlineData(9, "in")]
    [InlineData(10, "out")]
    [InlineData(3, "out")]
    public void ExclusiveRange_IncludesItsStartButNotItsEnd(int value, string expected)
    {
        AssertRuns($$"""
            func Main() {
                Print(when {{value}} { in 4..<10 -> "in"; else -> "out" })
            }
            """, expected + "\n");
    }

    [Theory]
    [InlineData(4, "in")]
    [InlineData(10, "in")]
    [InlineData(11, "out")]
    [InlineData(3, "out")]
    public void InclusiveRange_IncludesBothEnds(int value, string expected)
    {
        AssertRuns($$"""
            func Main() {
                Print(when {{value}} { in 4...10 -> "in"; else -> "out" })
            }
            """, expected + "\n");
    }

    [Theory]
    [InlineData(-1, "outside")]
    [InlineData(0, "inside")]
    [InlineData(4, "inside")]
    [InlineData(5, "outside")]
    public void NegatedRange_MatchesValuesOutsideIt(int value, string expected)
    {
        AssertRuns($$"""
            func Main() {
                Print(when {{value}} { !in 0..<5 -> "outside"; else -> "inside" })
            }
            """, expected + "\n");
    }

    [Theory]
    [InlineData(0, "zero")]
    [InlineData(10, "ten")]
    public void NegatedInclusiveRange_ExcludesItsEdges(int value, string expected)
    {
        AssertRuns($$"""
            func Main() {
                let n = {{value}}
                Print(when n { !in 0...10 -> "outside"; 0 -> "zero"; else -> "ten" })
            }
            """, expected + "\n");
    }

    [Fact]
    public void UnsignedSubject_ComparesTheRangeAsUnsigned()
    {
        AssertRuns("""
            func Main() {
                let big: UInt32 = 4000000000
                Print(when big { in 0...10 -> "small"; else -> "large" })
            }
            """, "large\n");
    }

    [Fact]
    public void StringSubject_ComparesContents()
    {
        AssertRuns("""
            func Greeting(language: String): String = when language {
                "en" -> "hello"
                "es", "pt" -> "hola"
                else -> "?"
            }
            func Main() {
                let prefix = "e"
                Print(Greeting(prefix + "n"))
                Print(Greeting("pt"))
                Print(Greeting("fr"))
            }
            """, "hello\nhola\n?\n");
    }

    [Fact]
    public void ExhaustiveBoolWithoutElse_Runs()
    {
        AssertRuns("""
            func OnOff(flag: Bool): String {
                when flag {
                    true -> return "on"
                    false -> return "off"
                }
            }
            func Main() {
                Print(OnOff(true))
                Print(OnOff(false))
                Print(when 1 < 2 { false -> 0; true -> 1 })
            }
            """, "on\noff\n1\n");
    }

    [Fact]
    public void WhenStatementWithSubject_Runs()
    {
        AssertRuns("""
            func Main() {
                for i in 1...4 {
                    when i % 2 {
                        0 -> Print("$i even")
                        else -> Print("$i odd")
                    }
                }
            }
            """, "1 odd\n2 even\n3 odd\n4 even\n");
    }

    [Fact]
    public void Subject_IsEvaluatedExactlyOnce()
    {
        AssertRuns("""
            func Next(): Int {
                Print("evaluated")
                return 7
            }
            func Main() {
                let v = when Next() {
                    1 -> "one"
                    2, 3 -> "two or three"
                    in 4...6 -> "four to six"
                    !in 0...100 -> "huge"
                    else -> "seven"
                }
                Print(v)
            }
            """, "evaluated\nseven\n");
    }

    [Fact]
    public void RangeTest_EvaluatesBothBoundsOnceInOrder_EvenWhenTheFirstComparisonDecides()
    {
        AssertRuns("""
            func Bound(label: String, value: Int): Int {
                Print(label)
                return value
            }
            func Main() {
                Print(when 0 { in Bound("lo", 1)...Bound("hi", 9) -> "in"; else -> "out" })
                Print(when 5 { in Bound("lo", 1)..<Bound("hi", 9) -> "in"; else -> "out" })
                Print(when 0 { !in Bound("lo", 1)...Bound("hi", 9) -> "out"; else -> "in" })
                Print(when 9 { !in Bound("lo", 1)..<Bound("hi", 9) -> "out"; else -> "in" })
            }
            """, "lo\nhi\nout\nlo\nhi\nin\nlo\nhi\nout\nlo\nhi\nout\n");
    }

    [Fact]
    public void Conditions_AreTestedInOrderUpToTheFirstMatch()
    {
        AssertRuns("""
            func Test(label: String, result: Bool): Bool {
                Print(label)
                return result
            }
            func Main() {
                when {
                    Test("a", false), Test("b", false) -> Print("first")
                    Test("c", false), Test("d", true), Test("e", true) -> Print("second")
                    Test("f", true) -> Print("third")
                }
            }
            """, "a\nb\nc\nd\nsecond\n");
    }

    [Fact]
    public void BodiesMayBeComparisonsAndAssignments()
    {
        AssertRuns("""
            func Main() {
                var hits = 0
                for i in 1...4 {
                    let big = when { i == 2 -> i > 1; else -> i >= 3 && i != 4 }
                    when big {
                        true -> hits += 10
                        false -> hits = hits + 1
                    }
                }
                Print(hits)
            }
            """, "22\n");
    }

    [Fact]
    public void AssignmentBody_InAnExhaustiveWhen_AssignsDefinitely()
    {
        AssertRuns("""
            func Main() {
                let flag = false
                let label: String
                when flag {
                    true -> label = "on"
                    false -> label = "off"
                }
                Print(label)
            }
            """, "off\n");
    }

    [Fact]
    public void LongValue_WidensAnIntSubject()
    {
        AssertRuns("""
            func Main() {
                let n = 5
                Print(when n { 5L -> "five"; else -> "other" })
            }
            """, "five\n");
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
        Assert.Equal(DiagnosticDescriptors.Binder.WhenExpressionMissingElse.Id, diagnostic.Descriptor.Id);
        Assert.Equal((3, 13), text.GetLineAndColumn(diagnostic.Span.Start));
    }
}
