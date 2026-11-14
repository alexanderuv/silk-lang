using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>for</c> loops over integer ranges, compiled and executed.
/// </summary>
public sealed class ForLoopTests
{
    [Fact]
    public void TicketExample_Runs()
    {
        AssertRuns("""
            func SumTo(n: Int): Int {
                var sum = 0
                for i in 1...n { sum += i }
                return sum
            }

            func Main() {
                Print(SumTo(5))
                for i in 0..<3 { Print(i) }
            }
            """, "15\n0\n1\n2\n");
    }

    [Theory]
    [InlineData("1...4", "1,2,3,4,")]
    [InlineData("1..<4", "1,2,3,")]
    [InlineData("5...1", "")]
    [InlineData("3..<3", "")]
    [InlineData("4..<3", "")]
    [InlineData("7...7", "7,")]
    [InlineData("7..<8", "7,")]
    [InlineData("-2...1", "-2,-1,0,1,")]
    public void Range_VisitsExactlyItsElements(string range, string expected)
    {
        AssertRuns($$"""
            func Main() {
                var s = ""
                for i in {{range}} { s = s + i + "," }
                Print(s)
            }
            """, expected + "\n");
    }

    [Fact]
    public void BoundsFromExpressions_UseTheRangePrecedence()
    {
        AssertRuns("""
            func Main() {
                let n = 4
                var s = ""
                for i in 0...n-1 { s = s + i }
                for i in n-2..<n+1 { s = s + "|" + i }
                Print(s)
            }
            """, "0123|2|3|4\n");
    }

    [Fact]
    public void Bounds_AreEvaluatedOnceBeforeTheFirstIteration()
    {
        AssertRuns("""
            func Low(): Int {
                Print("low")
                return 1
            }
            func High(): Int {
                Print("high")
                return 3
            }
            func Main() {
                for i in Low()...High() { Print(i) }
            }
            """, "low\nhigh\n1\n2\n3\n");
    }

    [Fact]
    public void NestedFor_Runs()
    {
        AssertRuns("""
            func Main() {
                for i in 1...3 {
                    var row = ""
                    for j in 1...i { row = row + j }
                    Print(row)
                }
            }
            """, "1\n12\n123\n");
    }

    [Fact]
    public void ForInsideWhile_Runs()
    {
        AssertRuns("""
            func Main() {
                var round = 0
                while round < 2 {
                    var total = 0
                    for i in 1...3 { total += i * (round + 1) }
                    Print(total)
                    round++
                }
            }
            """, "6\n12\n");
    }

    [Theory]
    [InlineData("2147483645...2147483647", "3")]
    [InlineData("2147483645..<2147483647", "2")]
    [InlineData("-2147483648...-2147483647", "2")]
    public void IntRangeAtTheLimit_StopsWithoutOverflow(string range, string count)
    {
        AssertRuns($$"""
            func Main() {
                var n = 0
                for i in {{range}} { n++ }
                Print(n)
            }
            """, count + "\n");
    }

    [Fact]
    public void LongRangeAtTheLimit_StopsWithoutOverflow()
    {
        AssertRuns("""
            func Main() {
                var n = 0
                var last = 0L
                for i in 9223372036854775805L...9223372036854775807L {
                    n++
                    last = i
                }
                Print(n)
                Print(last)
            }
            """, "3\n9223372036854775807\n");
    }

    [Theory]
    [InlineData("UInt8", "253", "255", "...", "3")]
    [InlineData("UInt8", "253", "255", "..<", "2")]
    [InlineData("UInt32", "4294967293", "4294967295", "...", "3")]
    [InlineData("UInt32", "4294967293", "4294967295", "..<", "2")]
    [InlineData("Int8", "125", "127", "...", "3")]
    [InlineData("UInt16", "0", "65535", "...", "65536")]
    public void NarrowAndUnsignedRangesAtTheLimit_StopWithoutOverflow(string type, string low, string high, string op, string count)
    {
        AssertRuns($$"""
            func Main() {
                let lo: {{type}} = {{low}}
                let hi: {{type}} = {{high}}
                var n = 0
                for i in lo{{op}}hi { n++ }
                Print(n)
            }
            """, count + "\n");
    }

    [Fact]
    public void UnsignedRange_ComparesBoundsAsUnsigned()
    {
        // 4294967295 is -1 when read as signed: a signed comparison would skip the loop.
        AssertRuns("""
            func Main() {
                let lo: UInt32 = 1
                let hi: UInt32 = 4294967295
                var n = 0
                for i in lo...hi {
                    n++
                    if n == 3 { return }
                }
                Print("not reached")
            }
            """, "");
    }

    [Fact]
    public void AnnotatedLoopVariable_UsesTheAnnotatedType()
    {
        AssertRuns("""
            func Main() {
                var total = 0L
                for i: Long in 1...3 { total += i * 1000000000000L }
                Print(total)
            }
            """, "6000000000000\n");
    }

    [Fact]
    public void LoopVariableIsAFreshValueEachIteration()
    {
        AssertRuns("""
            func Main() {
                for i in 1...2 {
                    let doubled = i * 2
                    Print(doubled)
                }
            }
            """, "2\n4\n");
    }

    [Theory]
    [InlineData("let")]
    [InlineData("var")]
    public void KeywordOnTheLoopVariable_ProducesNoAssembly(string keyword)
    {
        var (diagnostics, text) = CompileWithErrors($$"""
            func Main() {
                for {{keyword}} i in 1...3 { }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.LoopVariableKeyword.Id, diagnostic.Descriptor.Id);
        Assert.Equal((2, 9), text.GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public void AssigningTheLoopVariable_ProducesNoAssembly()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                for i in 1...3 { i = 0 }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.CannotAssignToLoopVariable.Id, diagnostic.Descriptor.Id);
        Assert.Equal((2, 22), text.GetLineAndColumn(diagnostic.Span.Start));
    }
}
