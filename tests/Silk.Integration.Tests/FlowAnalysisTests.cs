using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Programs whose validity depends on flow analysis, compiled and executed.
/// </summary>
public sealed class FlowAnalysisTests
{
    [Fact]
    public void AssignmentOnBothBranches_RunsWithTheAssignedValue()
    {
        AssertRuns("""
            func Pick(c: Bool): String {
                let label: String
                if c { label = "yes" } else { label = "no" }
                return label
            }
            func Main() {
                Print(Pick(true))
                Print(Pick(false))
            }
            """, "yes\nno\n");
    }

    [Fact]
    public void FunctionReturningFromBothBranches_Runs()
    {
        AssertRuns("""
            func Max(a: Int, b: Int): Int {
                if a > b { return a } else { return b }
            }
            func Main() {
                Print(Max(3, 7))
                Print(Max(9, 2))
            }
            """, "7\n9\n");
    }

    [Fact]
    public void FunctionEndingInWhileTrue_ReturnsFromInsideTheLoop()
    {
        AssertRuns("""
            func FirstSquareAbove(n: Int): Int {
                var i = 0
                while true {
                    if i * i > n { return i * i }
                    i++
                }
            }
            func Main() {
                Print(FirstSquareAbove(10))
            }
            """, "16\n");
    }

    [Fact]
    public void FunctionEndingInDoWhileTrue_ReturnsFromInsideTheLoop()
    {
        AssertRuns("""
            func Collatz(start: Int): Int {
                var n = start
                var steps = 0
                do {
                    if n == 1 { return steps }
                    if n % 2 == 0 { n = n / 2 } else { n = 3 * n + 1 }
                    steps++
                } while true
            }
            func Main() {
                Print(Collatz(6))
            }
            """, "8\n");
    }

    [Fact]
    public void ReturnInsideUnitFunction_StopsIt()
    {
        AssertRuns("""
            func Check(x: Int) {
                if x < 0 {
                    Print("negative")
                    return
                }
                Print("ok")
            }
            func Main() {
                Check(-1)
                Check(1)
            }
            """, "negative\nok\n");
    }

    [Fact]
    public void ReturnNestedInAnArgument_LeavesTheFunctionBeforeTheCall()
    {
        AssertRuns("""
            func Sum(a: Int, b: Int): Int {
                Print("called")
                return a + b
            }
            func F(): Int {
                return Sum(1, return 2)
            }
            func Main() {
                Print(F())
            }
            """, "2\n");
    }

    [Fact]
    public void UnreachableCode_IsAWarningAndTheProgramStillRuns()
    {
        AssertRuns("""
            func Main() {
                Print("before")
                return
                Print("after")
            }
            """, "before\n");
    }

    [Fact]
    public void UseBeforeAssignment_ProducesNoAssembly()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                var x: Int
                Print(x)
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, diagnostic.Descriptor.Id);
        Assert.Equal((3, 11), text.GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public void MissingReturnOnOneBranch_ProducesNoAssembly()
    {
        var (diagnostics, _) = CompileWithErrors("""
            func F(c: Bool): Int {
                if c { return 1 }
            }
            func Main() { }
            """);
        Assert.Contains(diagnostics, d => d.Descriptor.Id == DiagnosticDescriptors.Binder.MissingReturnValue.Id);
    }
}
