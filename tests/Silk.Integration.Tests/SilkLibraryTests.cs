using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs of another Silk assembly, whose metadata says which members are <c>mutating</c> (rule 4.4
/// and runtime semantics 11.4), unlike that of any other .NET assembly (rule 4.4.3).
/// </summary>
public sealed class SilkLibraryTests : IDisposable
{
    private readonly SilkLibrary _shapes = new("Shapes", """
        namespace Shapes

        public struct Point(let X: Int, let Y: Int) {
            func Sum(): Int = X + Y
            func Plus(other: Point): Point = Point(X + other.X, Y + other.Y)
        }
        public struct Counter(var Count: Int, let Name: String) {
            mutating func Add(n: Int): Int { Count += n; return Count }
            mutating func Clear() { self = Counter(0, "cleared") }
            func Get(): Int = Count
        }
        public struct Pair(var A: Counter, let B: Counter)
        public struct Box(let W: Int = 3, let Corner: Point = Point(1, 2))
        public struct Empty
        public struct Gauge(var Level: Int, private let Name: String = "g") {
            var Percent: Int
                get() = Level * 10
                mutating set(value) { Level = value / 10 }
            var Alarm: Int
                get() = Level
                set(value) { Print("$Name: alarm $value at $Level") }
            init(text: String, more: Int) { self.init(Int.Parse(text) + more) }
        }
        func Main() { }
        """);

    public void Dispose() => _shapes.Dispose();

    [Fact]
    public Task Struct_IsCreatedAndRead_AndItsMethodsAreCalled() => AssertRunsAsync("""
        import Shapes

        func Main() {
            let p = Point(1, Y: 2)
            Print("${p.X} ${p.Y} ${p.Sum()} ${p.Plus(Point(10, 20)).Sum()}")
            Print("$p ${p == Point(1, 2)} ${p.Equals(Point(2, 1))} ${p.Copy(5, 6)}")
            Print(when p { Point(0, 0) -> "origin"; Point(1, 2) -> "found"; else -> "other" })
            Print("${Box()} ${Empty()}")
        }
        """, """
        1 2 3 33
        Point(X=1, Y=2) true false Point(X=5, Y=6)
        found
        Box(W=3, Corner=Point(X=1, Y=2)) Empty()

        """, _shapes.Options);

    [Fact]
    public Task MutatingMember_ChangesTheStructWhereItMayChange() => AssertRunsAsync("""
        import Shapes

        struct Holder(var Held: Counter) {
            mutating func Up(): Int = Held.Add(10)
            mutating func Bump(): Int { Held.Count = 100; return 1 }
        }
        func Main() {
            var c = Counter(0, "c")
            Print("${c.Add(2)} ${c.Get()}")
            c.Count += 5
            Print(c)
            c.Clear()
            Print(c)

            // The copy is stored back, and read only after the arguments ran (rules 4.4.2 and 4.4.2.1).
            var h = Holder(Counter(1, "h"))
            Print("${h.Held.Add(1)} ${h.Up()} ${h.Held.Add(h.Bump())}")
            h.Held.Count++
            Print(h)
        }
        """, """
        2 2
        Counter(Count=7, Name=c)
        Counter(Count=0, Name=cleared)
        2 12 101
        Holder(Held=Counter(Count=102, Name=h))

        """, _shapes.Options);

    [Fact]
    public Task MutatingMember_ChangesTheStructInAPropertyOfTheOtherAssembly() => AssertRunsAsync("""
        import Shapes

        class Holder(var Pair: Pair) { func Bump(): Int { Pair.A.Count = 100; return 1 } }
        func Main() {
            var p = Pair(Counter(1, "a"), Counter(2, "b"))
            Print(p.A.Add(1) + p.A.Add(2))
            p.A.Count += 5
            Print(p)
            let h = Holder(p)
            // The arguments run before the copies are read.
            Print("${h.Pair.A.Add(h.Bump())} ${h.Pair.A.Get()}")
            h.Pair.A.Clear()
            Print(h.Pair)
        }
        """, """
        6
        Pair(A=Counter(Count=9, Name=a), B=Counter(Count=2, Name=b))
        101 101
        Pair(A=Counter(Count=0, Name=cleared), B=Counter(Count=2, Name=b))

        """, _shapes.Options);

    [Theory]
    [InlineData("let c = Counter(0, \"\"); c.Add(1)", "SILK2105 5:27: Cannot call 'mutating' method 'Counter.Add' because 'c' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("p.Clear()", "SILK2105 5:3: Cannot call 'mutating' method 'Counter.Clear' because 'p' is a parameter; copy it into a 'var' first")]
    [InlineData("Counter(0, \"\").Clear()", "SILK2105 5:16: Cannot call 'mutating' method 'Counter.Clear' because it belongs to a copy returned by a call")]
    [InlineData("(p.Count > 0 ? p : p).Clear()", "SILK2105 5:23: Cannot call 'mutating' method 'Counter.Clear' because it belongs to a temporary copy")]
    [InlineData("var h = Holder(p); h.Kept.Clear()", "SILK2105 5:27: Cannot call 'mutating' method 'Counter.Clear' because 'Kept' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var r = Pair(p, p); r.B.Clear()", "SILK2105 5:25: Cannot call 'mutating' method 'Counter.Clear' because property 'B' has no setter")]
    [InlineData("let c = Counter(0, \"\"); c.Count = 1", "SILK2087 5:27: Cannot change 'Count' because 'c' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var q = Point(1, 2); q.X = 3", "SILK2085 5:24: Cannot assign to 'Point.X' because it has no setter")]
    [InlineData("Print(Point())", "SILK2050 5:13: No argument for parameter 'X' of 'Point'", "SILK2050 5:13: No argument for parameter 'Y' of 'Point'")]
    [InlineData("Print(Point(1))", "SILK2050 5:14: No argument for parameter 'Y' of 'Point'")]
    public void WhatWouldLoseAChange_AndAMissingArgument_AreErrors(string statement, params string[] expected) => AssertDiagnostics(_shapes.Options, $$"""
        import Shapes

        struct Holder(let Kept: Counter)
        func F(p: Counter) {
        {{statement}}
        }
        func Main() { }
        """, expected);

    [Fact]
    public void MutatingMember_OfAPropertyOfSelf_IsAnErrorWhereSelfCannotChange() => AssertDiagnostics(_shapes.Options, """
        import Shapes

        struct Holder(var Held: Counter) {
            func Up() { Held.Add(1) }
            mutating func UpBy(n: Int = Held.Add(1)) { Held.Add(n) }
        }
        func Main() { }
        """,
        "SILK2105 4:22: Cannot call 'mutating' method 'Counter.Add' because 'Holder.Up' is not 'mutating'; mark it 'mutating' to allow changes",
        "SILK2105 5:38: Cannot call 'mutating' method 'Counter.Add' because a default value cannot change 'self'");

    /// <summary>
    /// The metadata of a setter says whether it changes the struct, and that of <c>Copy</c> that it is hidden (rule 4.4.8).
    /// </summary>
    [Fact]
    public Task SetterThatIsNotMutating_CanBeUsedOnAnyStruct() => AssertRunsAsync("""
        import Shapes

        class Holder(var Item: Gauge) {
            let Fixed: Gauge = Gauge(9)
        }
        func Main() {
            let g = Gauge("2", 1)
            g.Alarm = 5
            let h = Holder(g)
            h.Item.Percent = 80
            h.Item.Alarm = 6
            h.Fixed.Alarm = 7
            Print(h.Item)
        }
        """, "g: alarm 5 at 3\ng: alarm 6 at 8\ng: alarm 7 at 9\nGauge(Level=8, Name=g)\n", _shapes.Options);

    [Fact]
    public void MutatingSetterAndHiddenCopy_AreErrorsWhereTheyCannotBeUsed() => AssertDiagnostics(_shapes.Options, """
        import Shapes

        func Main() {
            let g = Gauge(1)
            g.Percent = 80
            g.Copy(Level: 2)
        }
        """,
        "SILK2087 5:7: Cannot change 'Percent' because 'g' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2066 6:7: 'Copy' is private and cannot be used here");
}
