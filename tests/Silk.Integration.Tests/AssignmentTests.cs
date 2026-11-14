using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class AssignmentTests
{
    [Fact]
    public async Task AssignmentAndCompoundAssignment_Run()
    {
        await AssertRunsAsync("""
            func Main() {
                var x = 1
                x = 5
                x += 2
                x *= 3
                Print(x)
                x -= 1
                x /= 4
                Print(x)
                x %= 3
                Print(x)
            }
            """, "21\n5\n2\n");
    }

    [Fact]
    public async Task Increment_PrefixYieldsNewValueAndPostfixOldValue()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                let a = i++
                let b = ++i
                Print(a)
                Print(b)
                Print(i)
            }
            """, "0\n2\n2\n");
    }

    [Fact]
    public async Task Decrement_PrefixYieldsNewValueAndPostfixOldValue()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                let a = i--
                let b = --i
                Print(a)
                Print(b)
                Print(i)
            }
            """, "0\n-2\n-2\n");
    }

    [Fact]
    public async Task IncrementStatements_LeaveTheStackBalanced()
    {
        // An unbalanced stack would fail verification before anything prints.
        await AssertRunsAsync("""
            func Main() {
                var i = 0
                i++
                ++i
                i--
                i++
                Print(i)
            }
            """, "2\n");
    }

    [Fact]
    public async Task IncrementInsideLargerExpression_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                var i = 5
                Print(i++ * 10 + i)
            }
            """, "56\n");
    }
}
