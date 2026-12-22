using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The examples <c>Point</c>, <c>Counter</c>, <c>Pair</c> and <c>Range</c> in section 4.2 of the
/// language specification, with calls that show what their comments say. The lines marked
/// <c>ERROR</c> are in tests of their own. The other examples there need features that come later.
/// </summary>
public sealed class SpecStructExampleTests
{
    // "Struct Declaration"
    private const string Declarations = """
        struct Point(let X: Int, let Y: Int)

        struct Counter(var Count: Int) {
            mutating func Increment() {
                Count += 1
            }

            func Get(): Int = Count
        }
        """;

    // "Structs Inside Properties and Subscripts", without the class of the example.
    private const string PairOfCounters = $$"""
        {{Declarations}}
        struct Pair(var A: Counter, let B: Counter)
        """;

    [Fact]
    public Task TheMutatingKeyword() => AssertRunsAsync($$"""
        {{Declarations}}
        func Main() {
            let c1 = Counter(0)
            Print(c1.Get())
            var c2 = Counter(0)
            c2.Increment()
            Print(c2.Get())
        }
        """, "0\n1\n");

    [Fact]
    public void TheMutatingKeyword_OnALet() => AssertDiagnostics($$"""
        {{Declarations}}
        func Main() {
            let c1 = Counter(0)
            c1.Increment()
        }
        """, "SILK2105 12:8: Cannot call 'mutating' method 'Counter.Increment' because 'c1' is declared with 'let'; declare it with 'var' to allow changes");

    [Fact]
    public Task StructInsideAProperty() => AssertRunsAsync($$"""
        {{PairOfCounters}}
        func Main() {
            var pair = Pair(Counter(0), Counter(0))
            pair.A.Count = 5
            Print(pair)
        }
        """, "Pair(A=Counter(Count=5), B=Counter(Count=0))\n");

    [Fact]
    public void StructInsideALetProperty() => AssertDiagnostics($$"""
        {{PairOfCounters}}
        func Main() {
            var pair = Pair(Counter(0), Counter(0))
            pair.B.Count = 5
        }
        """, "SILK2087 13:12: Cannot change 'Count' because 'B' is declared with 'let'; declare it with 'var' to allow changes");

    [Fact]
    public Task StructUsedThroughItsBackingField() => AssertRunsAsync($$"""
        {{Declarations}}
        struct Pair(var A: Counter) {
            mutating func Bump(): Int { A.Count = 10; return 5 }
            mutating func Add() { A.Count += Bump() }    // changes A in place
        }

        func Main() {
            var pair = Pair(Counter(1))
            pair.Add()
            Print(pair.A.Count)
        }
        """, "6\n");

    [Fact]
    public Task ReplacingAWholeStruct() => AssertRunsAsync("""
        struct Range(let Start: Int, let End: Int) {
            mutating func Clear() { self = Range(0, 0) }
        }

        func Main() {
            var range = Range(1, 5)
            range.Clear()
            Print(range)
        }
        """, "Range(Start=0, End=0)\n");

    [Fact]
    public Task Copy() => AssertRunsAsync($$"""
        {{Declarations}}
        func Main() {
            let p = Point(1, 2)
            let q = p.Copy(Y: 5)
            Print(q)
            Print(p)
        }
        """, "Point(X=1, Y=5)\nPoint(X=1, Y=2)\n");
}
