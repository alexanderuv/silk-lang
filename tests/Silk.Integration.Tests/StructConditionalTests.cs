using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs that the program declares as subjects, conditions and values of <c>when</c>, <c>if</c> and
/// the ternary, and jumps out of the arguments of their constructors and methods.
/// </summary>
public sealed class StructConditionalTests
{
    private const string Point = """
        struct Point(let X: Int, let Y: Int) {
            func Sum(a: Int = 0, b: Int = 0): Int = X + Y + a + b
        }

        """;

    [Fact]
    public Task Subject_IsComparedWithEachValueInOrder_AndEvaluatedOnce() => AssertRunsAsync(Point + """
        func Make(x: Int, y: Int): Point { Print("made $x $y"); return Point(x, y) }
        func Name(x: Int): String = when Make(x, 0) {
            Point(0, 0) -> "origin"
            Make(1, 0), Make(2, 0) -> "near"
            else -> "far"
        }
        func Main() {
            Print(Name(0))
            Print(Name(1))
            Print(Name(3))
            when Point(1, 1) { Point(0, 0) -> Print("not reached") }
            when Point(1, 1) { Point(1, 1) -> Print("reached") }
        }
        """, """
        made 0 0
        origin
        made 1 0
        made 1 0
        near
        made 3 0
        made 1 0
        made 2 0
        far
        reached

        """);

    [Fact]
    public Task Subject_IsACopy_AndComparesNestedStructsAndObjects() => AssertRunsAsync(Point + """
        struct Line(var From: Point, let Name: String) {
            mutating func Move(): Line { From = Point(9, 9); return self }
        }
        func Main() {
            var line = Line(Point(0, 0), "a")
            Print(when line {
                Line(Point(0, 0), "b") -> "name"
                Line(Point(1, 0), "a") -> "nested"
                line.Move() -> "changed"
                Line(Point(0, 0), "a") -> "unchanged"
                else -> "none"
            })
            let boxed: Any = line
            Print(when boxed { Line(Point(0, 0), "a") -> "before"; line -> "after"; else -> "none" })
            Print(when line.From { boxed -> "line"; Point(9, 9) -> "point"; else -> "none" })
        }
        """, "unchanged\nafter\npoint\n");

    [Fact]
    public Task Branches_GiveACopyOfTheStruct() => AssertRunsAsync("""
        struct Counter(var N: Int) { mutating func Up() { N += 1 } }
        func Pick(n: Int, a: Counter, b: Counter): Counter = when n { 0 -> a; 1 -> b; else -> Counter(n) }
        func Main() {
            var a = Counter(10)
            let b = Counter(20)
            for i in 0...2 {
                var ternary = i == 0 ? a : b
                ternary.Up()
                var chosen = if i == 0 { a } else if i == 1 { b } else { Counter(i) }
                chosen.N += 100
                var picked = Pick(i, a, b)
                picked.Up()
                Print("$ternary $chosen $picked ${(i == 1 ? b : a).N}")
            }
            Print("$a $b")
        }
        """, """
        Counter(N=11) Counter(N=110) Counter(N=11) 10
        Counter(N=21) Counter(N=120) Counter(N=21) 20
        Counter(N=21) Counter(N=102) Counter(N=3) 10
        Counter(N=10) Counter(N=20)

        """);

    [Fact]
    public Task Branches_OfAStructAndAny_AreBoxed() => AssertRunsAsync(Point + """
        func Main() {
            for i in 0...1 {
                let ternary: Any = i == 0 ? Point(1, 2) : "text"
                let chosen: Any = when i { 0 -> 5; else -> Point(3, 4) }
                Print("$ternary $chosen ${ternary == Point(1, 2)}")
            }
        }
        """, "Point(X=1, Y=2) 5 true\ntext Point(X=3, Y=4) false\n");

    [Fact]
    public Task Functions_TakeAndReturnStructs_WithDefaultsAndNamedArguments() => AssertRunsAsync(Point + """
        struct Size(let W: Int, let H: Int)
        func Draw(p: Point = Point(0, 0), s: Size = Size(p.X, 1)): String = "$p $s"
        func Log(n: Int): Int { Print(n); return n }
        func Kind(p: Point): String = "point"
        func Kind(s: Size): String = "size"
        func Kind(a: Any): String = "any"
        func Main() {
            Print(Draw())
            Print(Draw(Point(5, 5)))
            Print(Draw(s: Size(Log(1), Log(2)), p: Point(Y: Log(3), X: Log(4))))
            Print(Kind(Point(1, 1)) + " " + Kind(s: Size(1, 1)) + " " + Kind(1))
        }
        """, """
        Point(X=0, Y=0) Size(W=0, H=1)
        Point(X=5, Y=5) Size(W=5, H=1)
        1
        2
        3
        4
        Point(X=4, Y=3) Size(W=1, H=2)
        point size any

        """);

    // The harness runs ILVerify, which rejects a jump that leaves a value on the stack.
    [Theory]
    [InlineData("1 + Point(1, STOP).Sum()", 6)]
    [InlineData("1 + Point(Y: 1, X: STOP).X", 5)]
    [InlineData("1 + Point(1, 2).Sum(4, STOP)", 12)]
    [InlineData("1 + Point(1, 2).Sum(b: STOP)", 8)]
    [InlineData("1 + Point(1, 2).Sum(b: 5, a: STOP)", 13)]
    [InlineData("1 + Line(Point(1, 2), Point(STOP, 3)).To.X", 5)]
    [InlineData("1 + Line(To: Point(1, 2)).Moved(Point(STOP, 3)).From.X", 5)]
    [InlineData("1 + (Point(1, STOP) == Point(1, 4) ? 10 : 20)", 11)]
    [InlineData("1 + when Point(1, 2) { Point(0, 0) -> 0; Point(1, STOP) -> 5; else -> 6 }", 7)]
    [InlineData("1 + when Point(1, STOP) { Point(1, 4) -> 5; else -> 6 }", 6)]
    [InlineData("1 + counter.Add(STOP)", 5)]
    [InlineData("1 + holder.Held.Add(STOP)", 5)]
    [InlineData("1 + Point(1, 2).Copy(Y: STOP).Y", 5)]
    public async Task Jump_InAnArgument_LeavesTheExpression(string expression, int value)
    {
        var result = await RunAsync(Point + $$"""
            struct Line(let From: Point = Point(0, 0), let To: Point) { func Moved(p: Point): Line = Line(p, To) }
            struct Counter(var N: Int) { mutating func Add(n: Int): Int { N += n; return N } }
            struct Holder(var Held: Counter)
            func Returned(stop: Bool): Int {
                var counter = Counter(0)
                var holder = Holder(Counter(0))
                return {{expression.Replace("STOP", "(stop ? return -1 : 4)", StringComparison.Ordinal)}}
            }
            func Main() {
                var counter = Counter(0)
                var holder = Holder(Counter(0))
                Print(Returned(true))
                Print(Returned(false))
                for i in 1...4 {
                    Print({{expression.Replace("STOP", "(if i == 1 { continue } else if i == 3 { break } else { 4 })", StringComparison.Ordinal)}})
                }
                Print("${counter.N} ${holder.Held.N}")
            }
            """);

        Assert.Null(result.Exception);
        Assert.Equal(
            $"-1\n{value}\n{value}\n{(expression.Contains("counter", StringComparison.Ordinal) ? 4 : 0)} {(expression.Contains("holder", StringComparison.Ordinal) ? 4 : 0)}\n",
            result.Output);
    }

    [Theory]
    [InlineData("let a = b ? Point(1, 2) : Size(1)", "SILK2034 6:11: The branches of '? :' have incompatible types 'Point' and 'Size'")]
    [InlineData("let a = if b { Point(1, 2) } else { Size(1) }", "SILK2034 6:9: The branches of 'if' have incompatible types 'Point' and 'Size'")]
    [InlineData("let a = when b { true -> Point(1, 2); false -> Size(1) }", "SILK2034 6:9: The branches of 'when' have incompatible types 'Point' and 'Size'")]
    [InlineData("when Point(1, 2) { Size(1) -> { } }", "SILK2020 6:20: Operator '==' cannot be applied to operands of type 'Point' and 'Size'")]
    [InlineData("when Point(1, 2) { 1 -> { } }", "SILK2020 6:20: Operator '==' cannot be applied to operands of type 'Point' and 'Int'")]
    [InlineData("when Point(1, 2) { in 1...2 -> { } }", "SILK2045 6:20: A subject of type 'Point' cannot be tested against a range of 'Int'")]
    [InlineData("let a = when Point(1, 2) { Point(1, 2) -> 1 }", "SILK2042 6:9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value")]
    public void OtherTypes_AndAMissingElse_AreErrors(string statement, string expected) => AssertDiagnostics($$"""
        {{Point}}struct Size(let N: Int)
        func F(b: Bool) {
        {{statement}}
        }
        func Main() { }
        """, expected);
}
