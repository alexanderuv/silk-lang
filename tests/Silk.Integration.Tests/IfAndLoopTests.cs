using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>if</c> statements and <c>while</c> / <c>do-while</c> loops, compiled and executed.
/// </summary>
public sealed class IfAndLoopTests
{
    [Fact]
    public async Task TicketExample_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                var n = 3
                while n > 0 {
                    if n == 2 { Print("two") } else { Print(n) }
                    n -= 1
                }
                do { Print("once") } while false
            }
            """, "3\ntwo\n1\nonce\n");
    }

    [Theory]
    [InlineData(true, "yes\nafter\n")]
    [InlineData(false, "after\n")]
    public async Task IfWithoutElse_RunsTheBodyOnlyWhenTrue(bool condition, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                if {{(condition ? "true" : "false")}} { Print("yes") }
                Print("after")
            }
            """, expected);
    }

    [Theory]
    [InlineData(1, "small\n")]
    [InlineData(5, "big\n")]
    public async Task IfElse_RunsExactlyOneBranch(int value, string expected)
    {
        await AssertRunsAsync($$"""
            func Classify(x: Int) {
                if x < 3 {
                    Print("small")
                } else {
                    Print("big")
                }
            }
            func Main() {
                Classify({{value}})
            }
            """, expected);
    }

    [Fact]
    public async Task ElseIfChain_PicksTheFirstMatchingBranch()
    {
        await AssertRunsAsync("""
            func Sign(x: Int) {
                if x < 0 {
                    Print("negative")
                } else if x == 0 {
                    Print("zero")
                } else {
                    Print("positive")
                }
            }
            func Main() {
                Sign(-4)
                Sign(0)
                Sign(9)
            }
            """, "negative\nzero\npositive\n");
    }

    [Fact]
    public async Task While_WithZeroIterations_SkipsTheBody()
    {
        await AssertRunsAsync("""
            func Main() {
                var n = 0
                while n > 0 {
                    Print("never")
                }
                Print("done")
            }
            """, "done\n");
    }

    [Fact]
    public async Task While_WithSeveralIterations_RunsUntilTheConditionFails()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                var sum = 0
                while i < 5 {
                    sum += i
                    i++
                }
                Print(sum)
            }
            """, "10\n");
    }

    [Fact]
    public async Task DoWhile_FalseAtStart_RunsTheBodyOnce()
    {
        await AssertRunsAsync("""
            func Main() {
                var n = 10
                do {
                    Print(n)
                    n += 1
                } while n < 5
            }
            """, "10\n");
    }

    [Fact]
    public async Task DoWhile_RepeatsWhileTheConditionHolds()
    {
        await AssertRunsAsync("""
            func Main() {
                var n = 0
                do {
                    n += 1
                } while n < 4
                Print(n)
            }
            """, "4\n");
    }

    [Fact]
    public async Task NestedLoops_Run()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 1
                while i <= 3 {
                    var j = 1
                    var row = ""
                    while j <= i {
                        row = row + j
                        j++
                    }
                    Print(row)
                    i++
                }
            }
            """, "1\n12\n123\n");
    }

    [Fact]
    public async Task Shadowing_InsideABlock_UsesTheInnerVariable()
    {
        await AssertRunsAsync("""
            func Main() {
                let x = 1
                if x == 1 {
                    let x = "inner"
                    Print(x)
                }
                Print(x)
            }
            """, "inner\n1\n");
    }

    [Fact]
    public void VariableFromInnerBlock_IsOutOfScopeAfterwards()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                while false {
                    let inner = 1
                }
                Print(inner)
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UndefinedIdentifier.Id, diagnostic.Descriptor.Id);
        Assert.Equal((5, 11), text.GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public void NonBoolCondition_ProducesNoAssembly()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                var n = 3
                while n { n -= 1 }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.ConditionMustBeBool.Id, diagnostic.Descriptor.Id);
        Assert.Equal((3, 11), text.GetLineAndColumn(diagnostic.Span.Start));
    }
}
