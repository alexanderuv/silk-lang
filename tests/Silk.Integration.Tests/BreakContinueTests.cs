using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>break</c> and <c>continue</c>, unlabeled and labeled, compiled and executed.
/// </summary>
public sealed class BreakContinueTests
{
    [Fact]
    public async Task TicketExample_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                outer@ for i in 1...3 {
                    for j in 1...3 {
                        if j == 2 { continue@outer }
                        if i == 3 { break@outer }
                        Print("$i,$j")
                    }
                }
            }
            """, "1,1\n2,1\n");
    }

    [Fact]
    public async Task BreakInWhile_LeavesTheLoop()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                while true {
                    if i == 3 { break }
                    Print(i)
                    i++
                }
                Print("done")
            }
            """, "0\n1\n2\ndone\n");
    }

    [Fact]
    public async Task ContinueInWhile_RetestsTheCondition()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                while i < 5 {
                    i++
                    if i % 2 == 0 { continue }
                    Print(i)
                }
            }
            """, "1\n3\n5\n");
    }

    [Fact]
    public async Task BreakInDoWhile_LeavesTheLoop()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                do {
                    i++
                    if i == 2 { break }
                    Print(i)
                } while true
                Print("done")
            }
            """, "1\ndone\n");
    }

    [Fact]
    public async Task ContinueInDoWhile_StillChecksTheCondition()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                do {
                    i++
                    if i < 10 { continue }
                    Print("unreachable when the condition stops the loop")
                } while i < 3
                Print(i)
            }
            """, "3\n");
    }

    [Fact]
    public async Task BreakInFor_LeavesTheLoop()
    {
        await AssertRunsAsync("""
            func Main() {
                for i in 1...10 {
                    if i == 5 { break }
                    Print(i)
                }
            }
            """, "1\n2\n3\n4\n");
    }

    [Theory]
    [InlineData("...", "1\n3\n5\n7\n9\n")]
    [InlineData("..<", "1\n3\n5\n7\n9\n")]
    public async Task ContinueInFor_StillAdvancesTheVariable(string op, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                for i in 1{{op}}10 {
                    if i % 2 == 0 { continue }
                    Print(i)
                }
            }
            """, expected);
    }

    [Fact]
    public async Task ContinueInFor_AtTheLastElement_EndsTheLoop()
    {
        await AssertRunsAsync("""
            func Main() {
                var n = 0
                for i in 2147483646...2147483647 {
                    n++
                    continue
                }
                Print(n)
            }
            """, "2\n");
    }

    [Fact]
    public async Task JumpInTheHeaderOfALoop_IsForTheLoopAroundIt()
    {
        await AssertRunsAsync("""
            func Main() {
                for i in 1...3 {
                    for j in 1...(i == 2 ? break : 2) { Print("$i,$j") }
                }
                var n = 0
                while n < 3 {
                    n++
                    do { } while n == 2 ? continue : false
                    Print(n)
                }
            }
            """, "1,1\n1,2\n1\n3\n");
    }

    [Fact]
    public async Task LabeledBreak_AcrossTwoLevels()
    {
        await AssertRunsAsync("""
            func Main() {
                outer@ while true {
                    var j = 0
                    while true {
                        j++
                        if j == 3 { break@outer }
                        Print(j)
                    }
                }
                Print("out")
            }
            """, "1\n2\nout\n");
    }

    [Fact]
    public async Task LabeledContinue_AcrossTwoLevels()
    {
        await AssertRunsAsync("""
            func Main() {
                var hits = 0
                rows@ for i in 1...3 {
                    for j in 1...3 {
                        if j > i { continue@rows }
                        hits++
                    }
                }
                Print(hits)
            }
            """, "6\n");
    }

    [Fact]
    public async Task LabeledContinue_OnDoWhile_ChecksItsCondition()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                loop@ do {
                    i++
                    for j in 1...5 {
                        if j == 2 { continue@loop }
                        Print("$i:$j")
                    }
                } while i < 2
            }
            """, "1:1\n2:1\n");
    }

    [Fact]
    public async Task BreakInsideNestedIf_LeavesTheLoop()
    {
        await AssertRunsAsync("""
            func Main() {
                var total = 0
                for i in 1...100 {
                    if i > 3 {
                        if i % 2 == 0 {
                            break
                        }
                    }
                    total += i
                }
                Print(total)
            }
            """, "6\n");
    }

    [Fact]
    public async Task JumpsAsIfExpressionBranches_Run()
    {
        await AssertRunsAsync("""
            func Main() {
                for i in 1...9 {
                    let half = if i % 2 == 0 { i / 2 } else { continue }
                    let small = if half < 4 { half } else { break }
                    Print(small)
                }
            }
            """, "1\n2\n3\n");
    }

    [Fact]
    public async Task BreakInsideAnOperand_DropsThePendingValue()
    {
        await AssertRunsAsync("""
            func Main() {
                var total = 0
                for i in 1...5 {
                    total = total + (if i < 4 { i } else { break })
                }
                Print(total)
            }
            """, "6\n");
    }

    [Fact]
    public async Task WhileTrueWithBreak_ThenReturn_Runs()
    {
        await AssertRunsAsync("""
            func FirstMultiple(k: Int, above: Int): Int {
                var n = above + 1
                while true {
                    if n % k == 0 { break }
                    n++
                }
                return n
            }
            func Main() {
                Print(FirstMultiple(7, 20))
            }
            """, "21\n");
    }
}
