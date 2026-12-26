using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The ternary <c>condition ? whenTrue : whenFalse</c>, compiled and executed.
/// </summary>
public sealed class TernaryTests
{
    [Fact]
    public async Task OnlyTheSelectedBranch_IsEvaluated()
    {
        await AssertRunsAsync("""
            func Note(label: String, value: Int): Int {
                Print(label)
                return value
            }

            func Main() {
                Print(true ? Note("yes", 1) : Note("no", 2))
                Print(false ? Note("yes", 3) : Note("no", 4))
            }
            """, "yes\n1\nno\n4\n");
    }

    [Fact]
    public async Task ConditionIsEvaluatedOnce_BeforeEitherBranch()
    {
        await AssertRunsAsync("""
            func Check(value: Bool): Bool {
                Print("check")
                return value
            }

            func Main() {
                Print(Check(true) ? "first" : "second")
            }
            """, "check\nfirst\n");
    }

    [Fact]
    public async Task RecursiveFactorial_Runs()
    {
        await AssertRunsAsync("""
            func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)

            func Main() {
                Print(Factorial(0))
                Print(Factorial(5))
                Print(Factorial(10))
            }
            """, "1\n120\n3628800\n");
    }

    [Fact]
    public async Task NestedTernary_GroupsToTheRight()
    {
        await AssertRunsAsync("""
            func Sign(x: Int): String = x > 0 ? "positive" : x < 0 ? "negative" : "zero"

            func Main() {
                Print(Sign(3))
                Print(Sign(-3))
                Print(Sign(0))
            }
            """, "positive\nnegative\nzero\n");
    }

    [Fact]
    public async Task BranchesWidenToTheirCommonType()
    {
        await AssertRunsAsync("""
            func Main() {
                let big = true
                let i: Int = 7
                let n = big ? 5000000000L : i
                Print(n)
                let b: UInt8 = big ? 200 : 1
                Print(b)
            }
            """, "5000000000\n200\n");
    }

    [Fact]
    public async Task TernaryAsNamedArgument_AndInAStringTemplate()
    {
        await AssertRunsAsync("""
            func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

            func Main() {
                let formal = false
                Print(Greet(greeting: formal ? "Good day" : "Hi", name: "Ann"))
                let n = 3
                Print("${n == 1 ? "one item" : "many items"}")
            }
            """, "Hi, Ann!\nmany items\n");
    }

    [Fact]
    public async Task TernaryInStatementPosition_RunsOneBranch()
    {
        await AssertRunsAsync("""
            func Main() {
                let c = false
                c ? Print("then") : Print("else")
            }
            """, "else\n");
    }

    [Fact]
    public async Task Spacing_DoesNotChangeTheTernary()
    {
        await AssertRunsAsync("""
            func Main() {
                let a = false
                let b = 1
                let c = 2
                Print(a?b:c)
                Print(a ?b : c)
                Print(a? b : c)
                Print(!a?b:c)
            }
            """, "2\n2\n2\n1\n");
    }

    [Fact]
    public async Task Ternary_ContinuesOntoLinesStartingWithQuestionOrColon()
    {
        await AssertRunsAsync("""
            func Main() {
                let big = 10
                let label = big > 5
                    ? "big"
                    : "small"
                Print(label)
                let other = big < 5 ? "big"
                    : "small"
                Print(other)
            }
            """, "big\nsmall\n");
    }

    [Fact]
    public async Task BareReturnBranch_LeavesAUnitFunction()
    {
        await AssertRunsAsync("""
            func Show(c: Bool) {
                let r: Int = c ? return : 1
                Print(r)
            }

            func Main() {
                Show(true)
                Show(false)
            }
            """, "1\n");
    }

    [Fact]
    public async Task ReturningBranch_LeavesTheFunction()
    {
        await AssertRunsAsync("""
            func Half(x: Int): Int {
                let even = x % 2 == 0 ? x : return -1
                return even / 2
            }

            func Main() {
                Print(Half(8))
                Print(Half(7))
            }
            """, "4\n-1\n");
    }

    [Fact]
    public void TernaryForAPropertyOfAnUnknownType_NeedsNoCommonType()
        => AssertDiagnostics(
            """
            interface Shape
            class Rect : Shape
            class Circle : Shape
            class Page { var Main: Shap = Rect(); var Title: String = "a" }
            func Draw(page: Page, c: Bool) { page.Main = c ? Rect() : Circle() }
            func Rename(page: Page, c: Bool) { page.Titel = c ? 1 : "a" }
            func Main() { }
            """,
            "SILK2014 4:24: The type 'Shap' could not be found",
            "SILK2065 6:41: The type 'Page' has no member named 'Titel'");
}
