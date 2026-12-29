using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>if</c> as an expression, compiled and executed.
/// </summary>
public sealed class IfExpressionTests
{
    [Fact]
    public async Task TicketExample_Runs()
    {
        await AssertRunsAsync("""
            func Abs(x: Int): Int = if x >= 0 { x } else { -x }

            func Describe(x: Int): String {
                return if x == 0 { "zero" } else if x > 0 { "positive" } else { "negative" }
            }

            func Main() {
                Print(Abs(-5))
                Print(Describe(3))
                let label = if Abs(-2) > 1 { "big" } else { "small" }
                Print(label)
            }
            """, "5\npositive\nbig\n");
    }

    [Fact]
    public async Task InferredExpressionBody_UsesTheIfType()
    {
        await AssertRunsAsync("""
            func Max(a: Int, b: Int) = if a > b { a } else { b }
            func Main() {
                Print(Max(4, 9))
                Print(Max(9, 4))
            }
            """, "9\n9\n");
    }

    [Fact]
    public async Task IfAsCallArgument_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                let n = 4
                Print(if n % 2 == 0 { "even" } else { "odd" })
            }
            """, "even\n");
    }

    /// <summary>
    /// What follows the last block belongs to the whole <c>if</c> or <c>when</c>, and not to its last branch.
    /// </summary>
    [Fact]
    public Task WhatFollowsTheLastBlock_AppliesToTheWholeExpression()
        => AssertRunsAsync(
            """
            func Sum(c: Bool): Int = if c { 1 } else { 2 } + 5
            func Length(c: Bool): Int = if c { "one" } else { "three" }
                .Length
            func Doubled(n: Int): Int = when n { 1 -> 10; else -> 20 } * 2
            func Main() {
                Print("${Sum(true)} ${Sum(false)}")
                Print("${Length(true)} ${Length(false)}")
                Print("${Doubled(1)} ${Doubled(2)}")
            }
            """,
            "6 7\n3 5\n20 40\n");

    [Fact]
    public async Task NestedElseIfChain_PicksTheRightValue()
    {
        await AssertRunsAsync("""
            func Grade(score: Int): String = if score >= 90 {
                "A"
            } else if score >= 80 {
                "B"
            } else if score >= 70 {
                "C"
            } else {
                "F"
            }
            func Main() {
                Print(Grade(95))
                Print(Grade(85))
                Print(Grade(72))
                Print(Grade(10))
            }
            """, "A\nB\nC\nF\n");
    }

    [Fact]
    public async Task BranchesWidenToTheCommonType()
    {
        await AssertRunsAsync("""
            func Main() {
                let small = 7
                let big = 3000000000L
                let a = if small > 5 { small } else { big }
                let b = if small > 9 { small } else { big }
                Print(a + 1L)
                Print(b)
            }
            """, "8\n3000000000\n");
    }

    [Fact]
    public async Task BranchThatReturns_LeavesTheFunction()
    {
        await AssertRunsAsync("""
            func Half(x: Int): Int {
                let even = if x % 2 == 0 { x } else { return -1 }
                return even / 2
            }
            func Main() {
                Print(Half(10))
                Print(Half(7))
            }
            """, "5\n-1\n");
    }

    [Fact]
    public async Task BranchThatReturns_InsideAnOperand_DropsTheLeftOperand()
    {
        await AssertRunsAsync("""
            func F(c: Bool): Int {
                return 100 + if c { 1 } else { return -1 }
            }
            func Main() {
                Print(F(true))
                Print(F(false))
            }
            """, "101\n-1\n");
    }

    [Fact]
    public async Task BlockBranch_RunsItsStatementsBeforeProducingItsValue()
    {
        await AssertRunsAsync("""
            func Main() {
                let c = true
                let v = if c {
                    Print("computing")
                    let x = 20
                    x * 2 + 2
                } else {
                    0
                }
                Print(v)
            }
            """, "computing\n42\n");
    }

    [Fact]
    public async Task LoopInsideABranch_BelowAPendingOperand_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                let c = true
                Print(1000 + if c {
                    var i = 0
                    var sum = 0
                    while i < 4 {
                        sum += i
                        i++
                    }
                    sum
                } else { 0 })
            }
            """, "1006\n");
    }

    [Fact]
    public async Task LiteralBranches_AdaptToANarrowTarget()
    {
        await AssertRunsAsync("""
            func Main() {
                let c = false
                let b: UInt8 = if c { 1 } else { 250 }
                Print(b)
            }
            """, "250\n");
    }

    [Fact]
    public async Task BranchesWithoutACommonType_TakeTheExpectedType()
    {
        await AssertRunsAsync("""
            func Show(value: Double): String = "Double $value"

            func Main() {
                let a: Int16 = -3
                let b: UInt16 = 40000
                for i in 0..<2 {
                    let c = i == 0
                    let v: Double = if c { a } else { b }
                    Print(v)
                    Print(Show(when { c -> a; else -> b }))
                    Print(Show(c ? a : b))
                }
            }
            """, """
            -3
            Double -3
            Double -3
            40000
            Double 40000
            Double 40000

            """);
    }

    [Fact]
    public async Task ElseIfOfLiterals_AdaptsToAnEarlierBranch()
    {
        await AssertRunsAsync("""
            func Describe(value: UInt8): String = "UInt8 $value"
            func Describe(value: Int): String = "Int $value"

            func Main() {
                let b: UInt8 = 7
                for i in 0..<3 {
                    let v = if i == 0 { b } else if i == 1 { 1 } else { 255 }
                    Print(Describe(v))
                }
            }
            """, """
            UInt8 7
            UInt8 1
            UInt8 255

            """);
    }

    [Fact]
    public void IfWithoutElseUsedAsValue_ProducesNoAssembly()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                let v = if true { 1 }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.IfExpressionMissingElse.Id, diagnostic.Descriptor.Id);
        Assert.Equal((2, 13), text.GetLineAndColumn(diagnostic.Span.Start));
    }
}
