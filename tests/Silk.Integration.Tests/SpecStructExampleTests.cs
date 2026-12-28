using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The examples <c>Point</c>, <c>Counter</c>, <c>Money</c>, <c>Pair</c>, <c>Range</c> and <c>Steps</c> in section 4.2
/// of the language specification, and <c>Temperature</c> in section 4.8, with calls that show what their
/// comments say. The lines marked <c>ERROR</c> are in tests of their own. The other examples there need
/// features that come later.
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

    /// <summary>
    /// "Struct Bodies", with <c>Print</c> in place of <c>Require</c>, which comes later.
    /// </summary>
    [Fact]
    public Task StructBodies() => AssertRunsAsync("""
        struct Money(let Cents: Long) {
            init {
                if Cents < 0 { Print("Cents cannot be negative") }
            }

            init(euros: Long, cents: Long) : self(euros * 100 + cents) { }

            var Euros: Long
                get() = Cents / 100
        }

        func Main() {
            Print(Money(2, 50).Euros)
            Print(Money(-1))
        }
        """, "2\nCents cannot be negative\nMoney(Cents=-1)\n");

    [Fact]
    public Task ComputedPropertyWithAMutatingSetter() => AssertRunsAsync("""
        struct Temperature(var Celsius: Double) {
            var Fahrenheit: Double
                get() = Celsius * 1.8 + 32
                mutating set(value) { Celsius = (value - 32) / 1.8 }
        }

        func Main() {
            var t = Temperature(100)
            Print(t.Fahrenheit)
            t.Fahrenheit = 32
            Print(t)
        }
        """, "212\nTemperature(Celsius=0)\n");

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

    // "Structs and Interfaces"
    private const string Steps = """
        interface Steps {
            func Step()
            func Twice() { Step(); Step() }
        }

        struct Counter(var N: Int) : Steps {
            override mutating func Step() { N += 1 }
        }
        """;

    [Fact]
    public Task StructsAndInterfaces() => AssertRunsAsync($$"""
        {{Steps}}
        func Main() {
            var c = Counter(0)
            c.Step()
            Print(c.N)
            let s: Steps = c
            s.Step()
            Print("$c $s")
            s.Twice()
            Print("$c $s")
        }
        """, "1\nCounter(N=1) Counter(N=2)\nCounter(N=1) Counter(N=4)\n");

    [Fact]
    public void StructsAndInterfaces_WithADefaultThatChangesACopy() => AssertDiagnostics($$"""
        {{Steps}}
        func Main() {
            var c = Counter(0)
            c.Twice()
        }
        """, "SILK2285 11:7: Calling the default 'Steps.Twice' would change a copy of 'Counter', because its 'Step' is 'mutating'; convert it to 'Steps' first and use that value, as in 'let s: Steps = c'");

    private const string Numbered = """
        interface Numbered {
            func Next(): Int
            func Show(n: Int = Next(), by: Int = 1)
        }

        struct Ticket(var N: Int) : Numbered {
            override mutating func Next(): Int { N += 1; return N }
            override func Show(n: Int, by: Int) { Print("$n $by") }
        }
        """;

    [Fact]
    public Task StructsAndInterfaces_WithADefaultValueThatChangesNothing() => AssertRunsAsync($$"""
        {{Numbered}}
        func Main() {
            var t = Ticket(0)
            t.Show(t.Next())
            Print(t.N)
        }
        """, "1 1\n1\n");

    [Fact]
    public void StructsAndInterfaces_WithADefaultValueThatChangesACopy() => AssertDiagnostics($$"""
        {{Numbered}}
        func Main() {
            var t = Ticket(0)
            t.Show()
        }
        """, "SILK2290 12:7: The default value of 'n' may change a copy of 'Ticket', because 'Ticket.Next' is 'mutating'; pass an argument for it");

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
