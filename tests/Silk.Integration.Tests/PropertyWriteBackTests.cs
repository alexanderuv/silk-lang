using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Changing a struct that a property of a class or of a .NET type holds: a copy is changed and stored
/// back through the setter (rules 4.4.2 to 4.4.3).
/// </summary>
public sealed class PropertyWriteBackTests
{
    /// <summary>
    /// A class whose accessors print when they run, and functions that do.
    /// </summary>
    private const string Box = """

        struct Counter(var Count: Int, var Other: Int) {
            mutating func Increment() { Count += 1 }
            mutating func Add(n: Int): Int { Count += n; return Count }
            func Sum(n: Int): Int = Count + n
        }
        class Box {
            var Item: Counter = Counter(1, 2)
                get() { Print("get"); return field }
                set(value) { Print("set ${value.Count} ${value.Other}"); field = value }
        }
        func Get(box: Box): Box { Print("object"); return box }
        func F(): Int { Print("value"); return 7 }
        """;

    /// <summary>
    /// Asserts that <paramref name="statements"/> print the lines of <paramref name="trace"/>, which commas separate.
    /// </summary>
    private static Task AssertTraceAsync(string statements, string trace)
        => AssertRunsAsync($"func Main() {{\nlet box = Box()\n{statements}\n}}{Box}", Lines(trace));

    /// <summary>
    /// Asserts that <paramref name="statements"/>, which use a .NET <c>Pane</c> <c>w</c>, print the
    /// lines of <paramref name="trace"/>, which commas separate.
    /// </summary>
    private static Task AssertPaneTraceAsync(string statements, string trace) => AssertRunsAsync($$"""
        func Trace(n: Int): Int { Print("value $n"); return n }
        func Get(w: Pane): Pane { Print("object"); return w }
        func Main() {
            var w = Pane("w")
            {{statements}}
        }
        """, Lines(trace), WithLibrary);

    private static string Lines(string trace) => $"{trace.Replace(", ", "\n", StringComparison.Ordinal)}\n";

    // ---- Properties of the program's classes ----

    [Fact]
    public Task ExampleOfTheSpec_ChangesTheStructThatTheObjectHolds() => AssertRunsAsync("""
        struct Counter(var Count: Int) { mutating func Increment() { Count += 1 } }
        class Box(var Item: Counter) {
            func Set() { Item.Count = 5; Item.Increment() }
            func SetSelf() { self.Item.Count = 5; self.Item.Increment(); self.Item.Count++ }
        }
        func Main() {
            let box = Box(Counter(0))
            box.Item.Count = 5
            Print(box.Item.Count)
            box.Item.Increment()
            Print(box.Item.Count)
            let inside = Box(Counter(0))
            inside.Set()
            Print(inside.Item.Count)
            inside.SetSelf()
            Print(inside.Item.Count)
        }
        """, "5\n6\n6\n7\n");

    [Theory]
    [InlineData("Get(box).Item.Count = F()", "object, value, get, set 7 2")]
    [InlineData("Get(box).Item.Count += F()", "object, get, value, set 8 2")]
    [InlineData("Get(box).Item.Count++", "object, get, set 2 2")]
    [InlineData("Get(box).Item.Increment()", "object, get, set 2 2")]
    [InlineData("Get(box).Item.Add(F())", "object, value, get, set 8 2")]
    // Neither a read nor a method that is not 'mutating' stores anything back.
    [InlineData("Print(Get(box).Item.Count)", "object, get, 1")]
    [InlineData("Print(Get(box).Item.Sum(F()))", "object, get, value, 8")]
    public Task Change_RunsTheObjectAndEachAccessorOnce(string statement, string trace) => AssertTraceAsync(statement, trace);

    [Theory]
    [InlineData("Print(box.Item.Count++ * 10 + ++box.Item.Count)", "get, set 2 2, get, set 3 2, 13")]
    [InlineData("Print(box.Item.Add(2) * 10 + box.Item.Add(3))", "get, set 3 2, get, set 6 2, 36")]
    [InlineData("Print(box.Item.Add(box.Item.Count--))", "get, set 0 2, get, set 1 2, 1")]
    [InlineData("if box.Item.Add(2) == 3 && box.Item.Count-- == 3 { Print(\"yes\") }", "get, set 3 2, get, set 2 2, yes")]
    public Task ChangeInsideAnExpression_YieldsItsValueAfterTheWriteBack(string statement, string trace) => AssertTraceAsync(statement, trace);

    [Theory]
    // What the value stores is read, and its other properties survive, except when `+=` has read the struct before.
    [InlineData("box.Item.Count = Replace(box)", "5 60")]
    [InlineData("box.Item.Add(Replace(box))", "55 60")]
    [InlineData("box.Item.Count += Replace(box)", "6 2")]
    public Task ValueThatReplacesTheStruct_RunsBeforeTheCopyIsRead_ExceptForACompoundAssignment(string statement, string expected) => AssertRunsAsync($$"""
        struct Counter(var Count: Int, var Other: Int) { mutating func Add(n: Int) { Count += n } }
        class Box(var Item: Counter)
        func Replace(box: Box): Int { box.Item = Counter(50, 60); return 5 }
        func Main() {
            let box = Box(Counter(1, 2))
            {{statement}}
            Print("${box.Item.Count} ${box.Item.Other}")
        }
        """, $"{expected}\n");

    [Fact]
    public Task PathOfStructs_IsStoredBackUpToTheObject_WhichEndsIt() => AssertRunsAsync("""
        class C(var Count: Int)
        struct Q(var Count: Int)
        struct P(var Q: Q, let C: C)
        class A {
            var P: P = P(Q(1), C(2))
                get() { Print("get"); return field }
                set(value) { Print("set ${value.Q.Count}"); field = value }
        }
        class Outer(let A: A)
        func Main() {
            let a = A()
            a.P.Q.Count = 5
            a.P.Q.Count += 1
            Outer(a).A.P.Q.Count++
            a.P.C.Count = 5
            a.P.C.Count++
            Print("${a.P.Q.Count} ${a.P.C.Count}")
        }
        """, "get\nset 5\nget\nset 6\nget\nset 7\nget\nget\nget\nget\n7 6\n");

    [Theory]
    [InlineData("a.Y.K.Z.N = Replace(a)", "Q(N=5) 0 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("a.Y.K.Z.N += Replace(a)", "Q(N=6) 0 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("a.Y.K.Z = Q(Replace(a))", "Q(N=5) 0 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("a.Y.K.Z.Up(Replace(a))", "Q(N=6) 0 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("a.Y.K.Cells[0] = Replace(a)", "Q(N=1) 0 0 0 0 5 | Q(N=1) 0 0 0 0 0")]
    [InlineData("ByReference.Add(&a.Y.K.R.X, Replace(a))", "Q(N=1) 5 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("Top.K.Z.N = ReplaceTop(a)", "Q(N=5) 0 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("Top.K.Z.Up(ReplaceTop(a))", "Q(N=6) 0 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    [InlineData("ByReference.Add(&Top.K.R.X, ReplaceTop(a))", "Q(N=1) 5 0 0 0 0 | Q(N=1) 0 0 0 0 0")]
    // Two structs hold the same object.
    [InlineData("ByReference.GetBoth(&a.Y.K.R.X, &b.Y.K.R.Y)", "Q(N=1) 1 2 0 0 0 | Q(N=1) 1 2 0 0 0")]
    [InlineData("ByReference.GetBoth(&a.Y.K.R.X, &Top.K.R.Y)", "Q(N=1) 1 2 0 0 0 | Q(N=1) 1 2 0 0 0")]
    public async Task ObjectInAStruct_EndsThePath_InTheBodyOfTheStructAsOutside(string statement, string expected)
    {
        await AssertRunsAsync(Program("{ func Test(a: A, b: A) { " + statement + " } }", "P(C()).Test(a, b)"), $"{expected}\n", WithLibrary);
        await AssertRunsAsync(Program("\nfunc Test(a: A, b: A) { " + statement + " }", "Test(a, b)"), $"{expected}\n", WithLibrary);

        static string Program(string test, string call) => $$"""
            struct Q(var N: Int) { mutating func Up(n: Int) { N += n } }
            class C {
                var Z: Q = Q(1)
                var R: Area = Area()
                var Cells: Cells = SpotIndexer().Cells
            }
            class A(var Y: P)
            var Top: P = P(C())
            func Replace(a: A): Int { a.Y = P(C()); return 5 }
            func ReplaceTop(a: A): Int { Top = P(C()); a.Y = Top; return 5 }
            func Show(c: C): String = "${c.Z} ${c.R} ${c.Cells[0]}"
            func Main() {
                let c = C()
                let a = A(P(c))
                let b = A(P(c))
                Top = P(c)
                {{call}}
                Print("${Show(c)} | ${Show(a.Y.K)}")
            }
            struct P(var K: C) {{test}}
            """;
    }

    [Theory]
    // The setter of 'Y' runs only for what 'Replace' assigns.
    [InlineData("a.Y.K.Cells[0] = 5", "5 5\n")]
    [InlineData("a.Y.K.Cells[0] = Replace(a)", "set Y\n5 0\n")]
    [InlineData("a.Y.K.Cells[0] += Replace(a)", "set Y\n5 0\n")]
    public async Task DotNetObjectInAStruct_EndsThePath_InTheBodyOfTheStructAsOutside(string statement, string expected)
    {
        await AssertRunsAsync(Program("{ func Test(a: A) { " + statement + " } }", "a.Y.Test(a)"), expected, WithLibrary);
        await AssertRunsAsync(Program("\nfunc Test(a: A) { " + statement + " }", "Test(a)"), expected, WithLibrary);

        static string Program(string test, string call) => $$"""
            class A {
                var Y: P = P(SpotIndexer())
                    set(value) { Print("set Y"); field = value }
            }
            func Replace(a: A): Int { a.Y = P(SpotIndexer()); return 5 }
            func Main() {
                let a = A()
                let k = a.Y.K
                {{call}}
                Print("${k.Cells[0]} ${a.Y.K.Cells[0]}")
            }
            struct P(var K: SpotIndexer) {{test}}
            """;
    }

    [Fact]
    public Task StructThatDeclaresTheChange_IsChangedInAPropertyOfAnObjectToo() => AssertRunsAsync("""
        struct Point(var X: Int, var Y: Int)
        struct Line(var Start: Point, var End: Point) { mutating func Flip() { let s = Start; Start = End; End = s; End.X += 100 } }
        class Shape(var Line: Line)
        func Main() {
            var line = Line(Point(1, 2), Point(3, 4))
            line.Start.X = 5
            line.Flip()
            Print(line)
            let shape = Shape(Line(Point(1, 2), Point(3, 4)))
            shape.Line.Start.X = 5
            shape.Line.Flip()
            Print(shape.Line)
        }
        """, """
        Line(Start=Point(X=3, Y=4), End=Point(X=105, Y=2))
        Line(Start=Point(X=3, Y=4), End=Point(X=105, Y=2))

        """);

    [Theory]
    [InlineData("box.Item.Count = Int.Parse(\"x\")", typeof(FormatException), "")]
    [InlineData("box.Item.Count += Int.Parse(\"x\")", typeof(FormatException), "get\n")]
    [InlineData("box.Item.Divide(Int.Parse(\"x\"))", typeof(FormatException), "")]
    [InlineData("box.Item.Divide(0)", typeof(DivideByZeroException), "get\n")]
    public async Task Exception_BeforeTheSetter_KeepsItFromRunning(string statement, Type exception, string output)
    {
        var result = await RunAsync($$"""
            struct Counter(var Count: Int) { mutating func Divide(by: Int) { Count = 100; Count /= by } }
            class Box {
                var Item: Counter = Counter(1)
                    get() { Print("get"); return field }
                    set(value) { Print("set") }
            }
            func Main() {
                let box = Box()
                {{statement}}
            }
            """);

        Assert.IsType(exception, result.Exception);
        Assert.Equal(output, result.Output);
    }

    [Fact]
    public void StepThatMayNotChange_IsAnErrorThatNamesItAndTheReason() => AssertDiagnostics("""
        struct Q(var N: Int, let Fixed: Int) { mutating func Up() { N += 1 } }
        struct P(var Q: Q, let L: Q)
        class A(var P: P, let L: P) {
            var Computed: P
                get() = P
        }
        func Make(): P = P(Q(1, 2), Q(3, 4))
        func Main() {
            let a = A(Make(), Make())
            a.L.Q.N = 1
            a.P.L.N += 1
            a.Computed.Q.N++
            a.Computed.Q.Up()
            a.P.Q.Fixed = 1
            Make().Q.N = 1
            Make().Q.Up()
            Print("${a.Computed.Q.N} ${a.L.Q.N}")
        }
        """,
        "SILK2087 10:11: Cannot change 'N' because 'L' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2087 11:11: Cannot change 'N' because 'L' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2087 12:18: Cannot change 'N' because property 'Computed' has no setter",
        "SILK2105 13:18: Cannot call 'mutating' method 'Q.Up' because property 'Computed' has no setter",
        "SILK2022 14:11: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2087 15:14: Cannot change 'N' because it belongs to a copy returned by a call",
        "SILK2105 16:14: Cannot call 'mutating' method 'Q.Up' because it belongs to a copy returned by a call");

    // ---- .NET structs and properties ----

    [Fact]
    public Task DotNetStruct_ChangesInPropertiesOfTheProgramAndOfDotNet() => AssertRunsAsync("""
        class Win(var Area: System.Drawing.Rectangle)
        func Main() {
            let win = Win(System.Drawing.Rectangle(1, 2, 3, 4))
            win.Area.Location.X = 5
            win.Area.Width += 10
            win.Area.Size.Height++
            Print(win.Area)
            var area = System.Drawing.Rectangle(1, 2, 3, 4)
            area.Location.X = 9
            Print(area.X)
            // This method is not marked, so it runs on a copy.
            win.Area.Offset(100, 100)
            Print(win.Area.X)
        }
        """, "{X=5,Y=2,Width=13,Height=5}\n9\n5\n");

    [Theory]
    [InlineData("Get(w).Area.X = Trace(5)", "object, value 5, get w.Area, set w.Area 5 0 0 0")]
    [InlineData("Get(w).Area.X += Trace(5)", "object, get w.Area, value 5, set w.Area 5 0 0 0")]
    [InlineData("Print(Get(w).Area.X++)", "object, get w.Area, set w.Area 1 0 0 0, 0")]
    [InlineData("Print(++Get(w).Area.Center.X)", "object, get w.Area, set w.Area 0 0 1 0, 1")]
    [InlineData("w.Area.Corner.X = Trace(5)", "value 5, get w.Area, get Corner, set Corner 5, set w.Area 0 0 0 5")]
    [InlineData("w.Self.Area.Corner.Y++", "get w.Self, get w.Area, get Corner, set Corner 0, set w.Area 0 0 0 0")]
    [InlineData("w.Area.Corner = Spot(Trace(5))", "value 5, get w.Area, set Corner 5, set w.Area 0 0 0 5")]
    [InlineData("Pane.Shared = Area(); Pane.Shared.X = Trace(5)", "set Shared 0 0 0 0, value 5, get Shared, set Shared 5 0 0 0")]
    [InlineData("w.Area.X = if Trace(1) == 1 { Trace(2) } else { 3 }", "value 1, value 2, get w.Area, set w.Area 2 0 0 0")]
    public Task ChangeThroughADotNetProperty_RunsTheObjectAndEachAccessorOnce(string statement, string trace) => AssertPaneTraceAsync(statement, trace);

    [Theory]
    [InlineData("Print(w.Area.Grow(Trace(5)))", "get w.Area, value 5, 5")]
    [InlineData("Print(w.Area.Counted)", "get w.Area, 1")]
    [InlineData("Print(w.Area.Center.Move(3))", "get w.Area, 3")]
    [InlineData("w.Area.Owner = Fields(); w.Area.Owner.Spot.X = 5", "get w.Area, set w.Area 0 0 0 0, get w.Area")]
    public Task UseThatCannotTellAChange_StoresNothingBack(string statement, string trace) => AssertPaneTraceAsync(statement, trace);

    [Fact]
    public Task GetterThatChangesItsStruct_RunsOnACopyOfTheCopy() => AssertPaneTraceAsync("""
        w.Area.Counted += 5
        Print(w.Area.Reads)
        w.Area.CountedCorner.X = 3
        Print(w.Area.Reads)
        var area = Area()
        area.Counted += 5
        area.CountedCorner.X = 3
        Print("$area ${area.Reads}")
        """, "get w.Area, set w.Area 0 0 0 0, get w.Area, 6, get w.Area, set w.Area 0 0 0 3, get w.Area, 6, 0 0 0 3 7");

    [Theory]
    // A handle never changes, so it needs no place to be stored back to.
    [InlineData("w.Handle.Area.X = Trace(5)", "value 5, get w.Area, set w.Area 5 0 0 0")]
    [InlineData("let h = Handle(w); h.Area.X += Trace(5)", "get w.Area, value 5, set w.Area 5 0 0 0")]
    [InlineData("Handle(w).Area.X++", "get w.Area, set w.Area 1 0 0 0")]
    [InlineData("Holder(Handle(w)).H.Area.Corner.X = 5", "get w.Area, get Corner, set Corner 5, set w.Area 0 0 0 5")]
    public Task SetterThatDoesNotChangeItsStruct_EndsThePath(string statement, string trace) => AssertRunsAsync($$"""
        func Trace(n: Int): Int { Print("value $n"); return n }
        class Holder(let H: Handle)
        func Main() {
            let w = Pane("w")
            {{statement}}
        }
        """, Lines(trace), WithLibrary);

    [Fact]
    public Task IndexerOfAStructInAProperty_ChangesIt() => AssertRunsAsync("""
        class Holder(var Cells: Cells)
        func Main() {
            let s = SpotIndexer()
            s.Cells[0] = 1
            s.Cells[1] += 5
            let old = s.Cells[1]++
            let h = Holder(s.Cells)
            h.Cells[0]--
            Print("${s.Cells[0]} ${s.Cells[1]} $old ${h.Cells[0]} ${h.Cells[1]}")
        }
        """, "1 6 5 0 6\n", WithLibrary);

    // ---- Passing a field with '&' ----

    [Theory]
    [InlineData("Print(ByReference.Add(&w.Area.X, Trace(5)))", "value 5, get w.Area, set w.Area 5 0 0 0, 5")]
    [InlineData("ByReference.Marshalled(&w.Area.Center.X)", "get w.Area, set w.Area 0 0 1 0")]
    [InlineData("ByReference.Marshalled(&w.Area.Corner.X)", "get w.Area, get Corner, set Corner 1, set w.Area 0 0 0 1")]
    [InlineData("ByReference.Move(&w.Area.Center, 4)", "get w.Area, set w.Area 0 0 4 0")]
    [InlineData("ByReference.Add(amount: Trace(5), value: &Get(w).Area.X)", "value 5, object, get w.Area, set w.Area 5 0 0 0")]
    [InlineData("ByReference.Add(value: &Get(w).Area.X, amount: Trace(5))", "object, value 5, get w.Area, set w.Area 5 0 0 0")]
    [InlineData("Print(Int.TryParse(\"5\", &w.Area.X))", "get w.Area, set w.Area 5 0 0 0, true")]
    [InlineData("Pane.Shared = Area(); ByReference.Marshalled(&Pane.Shared.X)", "set Shared 0 0 0 0, get Shared, set Shared 1 0 0 0")]
    [InlineData("var text = \"\"; ByReference(&w.Area.X, &text); Print(text)", "get w.Area, set w.Area 1 0 0 0, created")]
    [InlineData("Print(ByReference().Pair(Trace(1), &w.Area.X))", "value 1, get w.Area, set w.Area 1 0 0 0, 1 0")]
    // The object is changed in place.
    [InlineData("w.Area.Owner = Fields(); ByReference.Marshalled(&w.Area.Owner.Spot.X)", "get w.Area, set w.Area 0 0 0 0, get w.Area")]
    public Task FieldPassedByReference_IsStoredBackAfterTheCall(string statement, string trace) => AssertPaneTraceAsync(statement, trace);

    [Theory]
    [InlineData("&w.Area.X, &w.Area.Y", "get w.Area, set w.Area 1 2 0 0")]
    [InlineData("&w.Area.Y, &w.Area.Center.X", "get w.Area, set w.Area 0 1 2 0")]
    [InlineData("&w.Area.Corner.X, &w.Area.Y", "get w.Area, get Corner, set Corner 1, set w.Area 0 2 0 1")]
    [InlineData("&w.Area.Y, &w.Area.Corner.X", "get w.Area, get Corner, set Corner 2, set w.Area 0 1 0 2")]
    [InlineData("&w.Area.Corner.X, &w.Area.Corner.X", "get w.Area, get Corner, set Corner 2, set w.Area 0 0 0 2")]
    [InlineData("&Pane.Shared.X, &Pane.Shared.Y", "get Shared, set Shared 1 2 0 0")]
    [InlineData("second: &w.Area.X, first: &w.Area.Y", "get w.Area, set w.Area 2 1 0 0")]
    // Whether these are one object is known only when the program runs.
    [InlineData("&w.Self.Area.X, &w.Area.Y", "get w.Self, get w.Area, set w.Area 1 2 0 0")]
    [InlineData("&w.Self.Area.X, &w.Self.Area.Y", "get w.Self, get w.Self, get w.Area, set w.Area 1 2 0 0")]
    [InlineData("&w.Area.X, &v.Area.Y", "get w.Area, get v.Area, set v.Area 0 2 0 0, set w.Area 1 0 0 0")]
    [InlineData("&w.Area.X, &(if true { w = v; w } else { v }).Area.Y", "get w.Area, get v.Area, set v.Area 0 2 0 0, set w.Area 1 0 0 0")]
    [InlineData("&w.Self.Area.Corner.X, &w.Area.Center.X", "get w.Self, get w.Area, get Corner, set Corner 1, set w.Area 0 0 2 1")]
    [InlineData("&w.Area.X, &w.Self.Area.Corner.X", "get w.Self, get w.Area, get Corner, set Corner 2, set w.Area 1 0 0 2")]
    [InlineData("&w.Self.Area.Corner.X, &v.Area.Corner.X",
        "get w.Self, get w.Area, get Corner, get v.Area, get Corner, set Corner 2, set v.Area 0 0 0 2, set Corner 1, set w.Area 0 0 0 1")]
    // A handle is read from the property like any other struct, and never stored back.
    [InlineData("&w.Handle.Area.X, &w.Handle.Area.Y", "get w.Area, set w.Area 1 2 0 0")]
    [InlineData("&w.Handle.Area.X, &v.Handle.Area.Y", "get w.Area, get v.Area, set v.Area 0 2 0 0, set w.Area 1 0 0 0")]
    public Task TwoFieldsPassedByReference_KeepBothChanges(string arguments, string trace) => AssertPaneTraceAsync($"""
        let v = Pane("v")
        ByReference.GetBoth({arguments})
        """, trace);

    /// <summary>
    /// The same for a property of a Silk class: both arguments use the accessors of the object's own class.
    /// </summary>
    [Fact]
    public Task FieldsOfASilkPropertyAndItsOverride_KeepBothChanges() => AssertRunsAsync("""
        open class A { open var P: Area = Area() }
        open class B : A() { override var P: Area = Area()
            get() { Print("get"); return field }
            set(v) { Print("set ${v.X} ${v.Y}"); field = v } }
        class C : B()
        func Fill(a: A, b: B, c: C) {
            ByReference.GetBoth(&a.P.X, &b.P.Y)
            ByReference.GetBoth(&c.P.Y, &a.P.X)
        }
        func Main() {
            let c = C()
            Fill(c, c, c)
        }
        """, "get\nset 1 2\nget\nset 2 1\n", WithLibrary);

    [Fact]
    public Task FieldsOfAPropertyAndItsOverride_KeepBothChanges() => AssertRunsAsync("""
        func Fill(pane: Pane, sub: SubPane) { ByReference.GetBoth(&pane.Area.X, &sub.Area.Y) }
        func Main() {
            let sub = SubPane("sub")
            Fill(sub, sub)
            Fill(Pane("other"), sub)
        }
        """, """
        get sub.Area
        set sub.Area 1 2 0 0
        get other.Area
        get sub.Area
        set sub.Area 1 2 0 0
        set other.Area 1 0 0 0

        """, WithLibrary);

    /// <summary>
    /// The property of a class and that of an interface which the class has are one property too.
    /// </summary>
    [Theory]
    [InlineData("a: A, b: I", "&a.P.X, &b.P.Y", "get, set 1 2")]
    [InlineData("a: I, b: A", "&a.P.X, &b.P.Y", "get, set 1 2")]
    [InlineData("a: J, b: A", "&a.P.X, &b.P.Y", "get, set 1 2")]
    // Neither class extends the other, so nothing but the interface says that the first and the last are one.
    [InlineData("a: I, b: A", "&Other().P.X, &b.P.X, &a.P.Y", "get, get, set 2 3, set 1 0")]
    [InlineData("a: I, b: A", "&b.P.X, &Other().P.X, &a.P.Y", "get, get, set 2 0, set 1 3")]
    [InlineData("a: I, b: A", "&Other().P.X, &a.P.X, &b.P.Y", "get, get, set 2 3, set 1 0")]
    public Task FieldsOfAPropertyAndOfTheInterfacePropertyItImplements_KeepBothChanges(string parameters, string arguments, string trace) => AssertRunsAsync($$"""
        interface I { var P: Area }
        interface J { var P: Area }
        open class Base { open var P: Area = Area() }
        class A : Base(), I, J { override var P: Area = Area()
            get() { Print("get"); return field }
            set(v) { Print("set ${v.X} ${v.Y}"); field = v } }
        class Other { var P: Area = Area()
            get() { Print("get"); return field }
            set(v) { Print("set ${v.X} ${v.Y}"); field = v } }
        func Fill({{parameters}}) { ByReference.{{(arguments.Count(static c => c == '&') == 2 ? "GetBoth" : "GetThree")}}({{arguments}}) }
        func Main() { let a = A(); Fill(a, a) }
        """, trace.Replace(", ", "\n", StringComparison.Ordinal) + "\n", WithLibrary);

    /// <summary>
    /// The base class declares the property, which implements that of the interface only in the subclass.
    /// </summary>
    [Fact]
    public Task FieldsOfAnInheritedPropertyThatImplementsAnother_KeepBothChanges_OfOneObjectOrTwo() => AssertRunsAsync("""
        interface I { var P: Area }
        open class Base { var P: Area = Area() }
        class A : Base(), I { }
        func Fill(a: A, b: I) { ByReference.GetBoth(&a.P.Y, &b.P.X) }
        func Main() {
            let a = A()
            Fill(a, a)
            Print(a.P)
            let b = A()
            Fill(b, a)
            Print("${a.P} | ${b.P}")
        }
        """, "2 1 0 0\n2 1 0 0 | 0 1 0 0\n", WithLibrary);

    /// <summary>
    /// The property of a class of the program is the one that it has for a .NET interface.
    /// </summary>
    [Fact]
    public Task FieldsOfAPropertyAndOfTheDotNetInterfacePropertyItImplements_KeepBothChanges() => AssertRunsAsync("""
        class A : IFramed { override var Area: Area = Area() }
        func Fill(a: A, b: IFramed) { ByReference.GetBoth(&a.Area.X, &b.Area.Y) }
        func Main() { let a = A(); Fill(a, a); Print(a.Area) }
        """, "1 2 0 0\n", WithLibrary);

    /// <summary>
    /// A class that implements the property of a .NET interface explicitly has another one of the name.
    /// </summary>
    [Fact]
    public Task FieldsOfAPropertyAndOfAnExplicitOneForADotNetInterface_StayApart() => AssertRunsAsync("""
        class A : IFramed { override var IFramed.Area: Area = Area(); var Area: Area = Area() }
        func Fill(a: A, b: IFramed) { ByReference.GetBoth(&a.Area.X, &b.Area.Y) }
        func Main() { let a = A(); Fill(a, a); Print("${a.Area} | ${(a as IFramed).Area}") }
        """, "1 0 0 0 | 0 2 0 0\n", WithLibrary);

    /// <summary>
    /// The interface property is one with that of each class, but these are not one with each other.
    /// </summary>
    [Theory]
    [InlineData("a, b, a", "1 3 0 0 | 2 0 0 0")]
    [InlineData("a, b, b", "1 0 0 0 | 2 3 0 0")]
    public Task FieldsOfThePropertiesOfTwoClassesAndOfTheirInterface_KeepEveryChange(string values, string expected) => AssertRunsAsync($$"""
        interface I { var P: Area }
        class A : I { override var P: Area = Area() }
        class B : I { override var P: Area = Area() }
        func Fill(a: A, b: B, c: I) { ByReference.GetThree(&a.P.X, &b.P.X, &c.P.Y) }
        func Main() {
            let a = A()
            let b = B()
            Fill({{values}})
            Print("${a.P} | ${b.P}")
        }
        """, $"{expected}\n", WithLibrary);

    /// <summary>
    /// An object can have another property for the interface than the one that the type shows: a .NET class can hide one or
    /// implement one explicitly. Every pair of arguments counts, in any order.
    /// </summary>
    [Fact]
    public void FieldsOfAnInterfacePropertyAndOfOneThatMayImplementIt_AreAnError() => AssertDiagnostics(WithLibrary, """
        interface I { var P: Area; var Area: Area }
        interface J { var P: Area }
        interface K { var P: Area }
        interface L : I { }
        open class Base { var P: Area = Area() }
        class Own : Pane("w"), J { override var P: Area = Area() }
        class Hidden : HiddenPane(), IFramed { func Test(framed: IFramed) { ByReference.GetBoth(&Area.X, &framed.Area.Y) } }
        func Test(i: I, j: J, k: K, l: L, base: Base, own: Own, pane: Pane, framed: IFramed, bordered: IBordered) {
            ByReference.GetBoth(&i.P.X, &j.P.Y)
            ByReference.GetBoth(&base.P.X, &i.P.Y)
            ByReference.GetBoth(&i.P.X, &base.P.Y)
            ByReference.GetBoth(&pane.Area.X, &framed.Area.Y)
            ByReference.GetBoth(&own.Area.X, &framed.Area.Y)
            ByReference.GetBoth(&pane.Area.X, &i.Area.Y)
            ByReference.GetBoth(&framed.Area.X, &bordered.Area.Y)
            ByReference.GetBoth(&framed.Area.X, &i.Area.Y)
            ByReference.GetBoth(second: &i.P.X, first: &j.P.Y)
            ByReference.GetThree(&own.P.X, &j.P.Y, &k.P.X)
            ByReference.GetThree(&k.P.X, &own.Area.X, &l.P.Y)
            ByReference.GetThree(&i.P.X, &l.P.Y, &base.P.X)
        }
        class Sized(i: I, j: J) : Measured(&i.P.X, &j.P.Y) { }
        func Main() { }
        """,
        "SILK2015 7:99: Changing property 'Area' through both 'Hidden' and 'IFramed' in one call is not yet supported by the compiler",
        "SILK2015 9:34: Changing property 'P' through both 'I' and 'J' in one call is not yet supported by the compiler",
        "SILK2015 10:37: Changing property 'P' through both 'Base' and 'I' in one call is not yet supported by the compiler",
        "SILK2015 11:34: Changing property 'P' through both 'I' and 'Base' in one call is not yet supported by the compiler",
        "SILK2015 12:40: Changing property 'Area' through both 'Pane' and 'IFramed' in one call is not yet supported by the compiler",
        "SILK2015 13:39: Changing property 'Area' through both 'Own' and 'IFramed' in one call is not yet supported by the compiler",
        "SILK2015 14:40: Changing property 'Area' through both 'Pane' and 'I' in one call is not yet supported by the compiler",
        "SILK2015 15:42: Changing property 'Area' through both 'IFramed' and 'IBordered' in one call is not yet supported by the compiler",
        "SILK2015 16:42: Changing property 'Area' through both 'IFramed' and 'I' in one call is not yet supported by the compiler",
        "SILK2015 17:49: Changing property 'P' through both 'I' and 'J' in one call is not yet supported by the compiler",
        "SILK2015 18:45: Changing property 'P' through both 'J' and 'K' in one call is not yet supported by the compiler",
        "SILK2015 19:48: Changing property 'P' through both 'K' and 'L' in one call is not yet supported by the compiler",
        "SILK2015 20:43: Changing property 'P' through both 'I' and 'Base' in one call is not yet supported by the compiler",
        "SILK2015 22:45: Changing property 'P' through both 'I' and 'J' in one call is not yet supported by the compiler");

    /// <summary>
    /// The interface property is another one if the class implements it explicitly, itself or in its base class, or if an
    /// interface does. The changes of the two are then kept apart.
    /// </summary>
    [Theory]
    [InlineData("class A : I { override var I.P: Area = Area(); var P: Area = Area() }")]
    [InlineData("open class Base : I { override var I.P: Area = Area() }\nclass A : Base() { var P: Area = Area() }")]
    [InlineData("open class Base : I { override var I.P: Area = Area() }\nclass A : Base(), I { override var I.P: Area = Area(); var P: Area = Area() }")]
    [InlineData("interface J : I { override var P: Area }\nopen class Base : I { override var I.P: Area = Area() }\nopen class Middle : Base(), J\nclass A : Middle() { var P: Area = Area() }")]
    public Task FieldsOfAPropertyAndOfAnExplicitOne_StayApart(string declarations) => AssertRunsAsync($$"""
        interface I { var P: Area }
        {{declarations}}
        func Fill(a: A, i: I) {
            ByReference.GetBoth(&a.P.X, &i.P.Y)
            ByReference.GetThree(&i.P.X, &a.P.Y, &a.P.Center.X)
        }
        func Main() { let a = A(); Fill(a, a); Print("${a.P} | ${(a as I).P}") }
        """, "1 2 3 0 | 1 2 0 0\n", WithLibrary);

    /// <summary>
    /// An explicit property for one interface can be the one for another as well, because a third interface joins the two. The
    /// types do not tell, so the call is rejected.
    /// </summary>
    [Fact]
    public void FieldsOfAPropertyAndOfAnExplicitOneForAJoinedInterface_AreNotSupportedYet() => AssertDiagnostics(
        WithLibrary,
        """
        interface I { var P: Area }
        interface K { var P: Area }
        interface J : I, K { override var P: Area }
        open class Base : K { override var K.P: Area = Area() }
        open class Middle : Base(), J
        class A : Middle() { var P: Area = Area() }
        func Fill(a: A, i: I) { ByReference.GetBoth(&a.P.X, &i.P.Y) }
        func Main() { let a = A(); Fill(a, a) }
        """,
        "SILK2015 7:54: Changing property 'P' through both 'A' and 'I' in one call is not yet supported by the compiler");

    /// <summary>
    /// The plain property is the one of the interface if the class lists the interface again and implements it with that.
    /// </summary>
    [Fact]
    public Task FieldsOfAPropertyThatImplementsTheInterfaceAgain_KeepBothChanges() => AssertRunsAsync("""
        interface I { var P: Area }
        open class Base : I { override var I.P: Area = Area() }
        class A : Base(), I { override var P: Area = Area() }
        func Fill(a: A, i: I) { ByReference.GetBoth(&a.P.X, &i.P.Y) }
        func Main() { let a = A(); Fill(a, a); Print(a.P) }
        """, "1 2 0 0\n", WithLibrary);

    /// <summary>
    /// A subclass of a class that can be extended may implement the interface property explicitly, so only the running program
    /// knows whether the two are one, also when no class of the program does.
    /// </summary>
    [Fact]
    public void FieldsOfAPropertyOfAnOpenClassAndOfItsInterface_AreAnError() => AssertDiagnostics(WithLibrary, """
        interface I { var P: Area }
        open class A : I { override var P: Area = Area()
            func Fill(i: I) { ByReference.GetBoth(&P.X, &i.P.Y) } }
        abstract class B : I { override var I.P: Area = Area(); var P: Area = Area() }
        class C : A(), I { override var I.P: Area = Area()
            func Test(i: I) { ByReference.GetBoth(&super.P.X, &i.P.Y) } }
        interface J : I { override var I.P: Area
            get() = Area()
            set(v) { } }
        open class Has { var P: Area = Area() }
        open class D : J
        class E : D() { var P: Area = Area() }
        func Fill(a: A, b: B, c: C, e: E, i: I) {
            ByReference.GetBoth(&a.P.X, &i.P.Y)
            ByReference.GetBoth(&i.P.X, &b.P.Y)
            ByReference.GetBoth(&i.P.X, &e.P.Y)
        }
        func Main() { }
        """,
        "SILK2015 3:50: Changing property 'P' through both 'A' and 'I' in one call is not yet supported by the compiler",
        "SILK2015 14:34: Changing property 'P' through both 'A' and 'I' in one call is not yet supported by the compiler",
        "SILK2015 15:34: Changing property 'P' through both 'I' and 'B' in one call is not yet supported by the compiler",
        "SILK2015 16:34: Changing property 'P' through both 'I' and 'E' in one call is not yet supported by the compiler");

    [Fact]
    public Task FieldsOfInterfacePropertiesThatCannotBeOne_StayApart() => AssertRunsAsync("""
        interface I { var P: Area; var Q: Area }
        interface J { var P: Area; var R: Spot }
        interface K { var R: Area }
        class A : I { override var P: Area = Area(); override var Q: Area = Area() }
        class B : J { override var P: Area = Area(); override var R: Spot = Spot() }
        class C : K { override var R: Area = Area() }
        func Fill(a: A, i: I, b: B, j: J, k: K) {
            ByReference.GetBoth(&a.P.X, &j.P.X)
            ByReference.GetBoth(&i.P.Y, &j.R.X)
            ByReference.GetBoth(&i.Q.X, &b.P.Y)
            ByReference.GetThree(&b.R.X, &k.R.X, &j.R.X)
            // A local says which one is changed first.
            var p = i.P
            ByReference.GetBoth(&p.Center.X, &j.P.Center.X)
            i.P = p
        }
        func Main() {
            let a = A()
            let b = B()
            let c = C()
            Fill(a, a, b, b, c)
            Print("${a.P} | ${a.Q} | ${b.P} | ${b.R.X} | ${c.R}")
        }
        """, "1 1 1 0 | 1 0 0 0 | 2 2 2 0 | 3 | 2 0 0 0\n", WithLibrary);

    /// <summary>
    /// An interface that overrides the property of two others has one property with each, in whatever order it lists them.
    /// </summary>
    [Theory]
    [InlineData("a: J, b: I")]
    [InlineData("a: J, b: K")]
    [InlineData("a: K, b: J")]
    [InlineData("a: J, b: L")]
    public Task FieldsOfAPropertyThatOverridesThoseOfTwoInterfaces_KeepBothChanges(string parameters) => AssertRunsAsync($$"""
        interface I { var P: Area }
        interface K { var P: Area }
        interface J : I, K { override var P: Area }
        interface L : K, I { override var P: Area }
        class A : J, L { override var P: Area = Area() }
        func Fill({{parameters}}) { ByReference.GetBoth(&a.P.X, &b.P.Y) }
        func Main() { let a = A(); Fill(a, a); Print(a.P) }
        """, "1 2 0 0\n", WithLibrary);

    [Theory]
    [InlineData("&P.X, &other.P.Y", "1 0 0 0\n0 2 0 0\n")]
    [InlineData("&other.P.X, &P.Y", "0 2 0 0\n1 0 0 0\n")]
    public Task FieldsOfAPrivatePropertyAndOfAnInterfacePropertyWithItsName_StayApart(string arguments, string expected) => AssertRunsAsync($$"""
        interface I { var P: Area }
        open class Base {
            private var P: Area = Area()
            func Fill(other: I) { ByReference.GetBoth({{arguments}}); Print(P) }
        }
        class A : Base(), I { override var P: Area = Area() }
        func Main() {
            let a = A()
            a.Fill(a)
            Print(a.P)
        }
        """, expected, WithLibrary);

    [Fact]
    public Task FieldsOfAPropertyOfSuperAndOfTheInterfacePropertyItImplements_KeepBothChanges_UnlessTheClassOverridesIt() => AssertRunsAsync("""
        interface I { var P: Area }
        open class Base { open var P: Area = Area() }
        class A : Base(), I {
            func Fill(other: I) { ByReference.GetBoth(&super.P.X, &other.P.Y) }
        }
        class B : Base(), I {
            override var P: Area = Area()
            func Fill(other: I) { ByReference.GetBoth(&super.P.X, &other.P.Y); Print(super.P) }
        }
        func Main() {
            let a = A()
            a.Fill(a)
            Print(a.P)
            let b = B()
            b.Fill(b)
            Print(b.P)
        }
        """, "1 2 0 0\n1 0 0 0\n0 2 0 0\n", WithLibrary);

    /// <summary>
    /// The interface property has a default that another interface overrides, or a class.
    /// </summary>
    [Theory]
    [InlineData("a: I, b: J", "C()")]
    [InlineData("a: J, b: I", "C()")]
    [InlineData("a: C, b: I", "C()")]
    [InlineData("a: J, b: C", "C()")]
    [InlineData("a: I, b: J", "D()")]
    [InlineData("a: D, b: I", "D()")]
    [InlineData("a: D, b: K", "D()")]
    public Task FieldsOfADefaultPropertyAndOfItsOverride_KeepBothChanges(string parameters, string value) => AssertRunsAsync($$"""
        class Store { var Area: Area = Area() }
        interface I {
            let S: Store
            var P: Area
                get() = S.Area
                set(v) { S.Area = v }
        }
        interface J : I {
            let T: Store
            override var P: Area
                get() = T.Area
                set(v) { T.Area = v }
        }
        interface K { var P: Area }
        class C : J {
            override let S: Store = Store()
            override let T: Store = Store()
        }
        class D : J, K {
            override let S: Store = Store()
            override let T: Store = Store()
            override var P: Area = Area()
        }
        func Fill({{parameters}}) { ByReference.GetBoth(&a.P.X, &b.P.Y) }
        func Main() {
            let a = {{value}}
            Fill(a, a)
            Print("${a.P} | ${a.S.Area}")
        }
        """, "1 2 0 0 | 0 0 0 0\n", WithLibrary);

    /// <summary>
    /// The default of an interface on <c>super</c> is the property of the object only if neither another interface nor a
    /// base class has a member that runs instead of it.
    /// </summary>
    [Theory]
    [InlineData("I", "&super.P.X, &other.P.Y", "1 2 0 0 | 1 2 0 0")]
    [InlineData("I", "&P.X, &super<I>.P.Y", "1 2 0 0 | 1 2 0 0")]
    [InlineData("I", "&super.P.X, &super<I>.P.Y", "1 2 0 0 | 1 2 0 0")]
    [InlineData("J, I", "&super.P.X, &other.P.Y", "0 0 0 0 | 1 2 0 0")]
    [InlineData("J, I", "&super<J>.P.X, &other.P.Y", "0 0 0 0 | 1 2 0 0")]
    [InlineData("J, I", "&super<I>.P.X, &other.P.Y", "1 0 0 0 | 0 2 0 0")]
    [InlineData("J, I", "&super<I>.P.X, &super.P.Y", "1 0 0 0 | 0 2 0 0")]
    [InlineData("J, I", "&P.X, &super<I>.P.Y", "0 2 0 0 | 1 0 0 0")]
    [InlineData("Base(), I", "&super.P.X, &other.P.Y", "0 0 0 0 | 1 2 0 0")]
    [InlineData("Base(), I", "&super<I>.P.X, &other.P.Y", "1 0 0 0 | 0 2 0 0")]
    [InlineData("Base(), I", "&super<I>.P.X, &super.P.Y", "1 0 0 0 | 0 2 0 0")]
    [InlineData("Base(), I", "&P.X, &super<I>.P.Y", "0 2 0 0 | 1 0 0 0")]
    // The class cannot see the interface whose default runs.
    [InlineData("Outer(), I", "&super.P.X, &other.P.Y", "0 0 0 0 | 1 2 0 0")]
    [InlineData("Outer(), I", "&super<I>.P.X, &super.P.Y", "1 0 0 0 | 0 2 0 0")]
    [InlineData("Outer(), I", "&super<I>.P.X, &P.Y", "1 0 0 0 | 0 2 0 0")]
    public Task FieldsOfADefaultOnSuperAndOfThePropertyOfTheObject_KeepBothChanges(string supertypes, string arguments, string expected) => AssertRunsAsync($$"""
        class Store { var Area: Area = Area() }
        var Other: Store = Store()
        interface I {
            let S: Store
            var P: Area
                get() = S.Area
                set(v) { S.Area = v }
        }
        interface J : I {
            override var P: Area
                get() = Other.Area
                set(v) { Other.Area = v }
        }
        open class Base { var P: Area = Area() }
        open class Outer : Outer.Hidden {
            private interface Hidden : I {
                override var P: Area
                    get() = Other.Area
                    set(v) { Other.Area = v }
            }
            override let S: Store = Store()
        }
        class C : {{supertypes}} {
            {{(supertypes.StartsWith("Outer", StringComparison.Ordinal) ? "" : "override let S: Store = Store()")}}
            func Test(other: C) { ByReference.GetBoth({{arguments}}) }
        }
        func Main() {
            let c = C()
            c.Test(c)
            Print("${c.S.Area} | ${c.P}")
        }
        """, $"{expected}\n", WithLibrary);

    [Fact]
    public Task FieldsOfStaticPropertiesOfTwoInterfaces_StayApart() => AssertRunsAsync("""
        func Main() {
            ByReference.GetBoth(&IFramed.Shared.X, &IBordered.Shared.Y)
            Print("${IFramed.Shared} | ${IBordered.Shared}")
        }
        """, "1 0 0 0 | 0 2 0 0\n", WithLibrary);

    /// <summary>
    /// A <c>private</c> property of a base class does not run instead of the default.
    /// </summary>
    [Fact]
    public Task FieldsOfADefaultOnSuperAndOnTheObject_KeepBothChanges_BesideAPrivatePropertyOfABaseClass() => AssertRunsAsync("""
        class Store { var Area: Area = Area() }
        interface I {
            let S: Store
            var Area: Area
                get() = S.Area
                set(v) { S.Area = v }
        }
        open class Base { private var Area: Area = Area() }
        class A : Base(), I {
            override let S: Store = Store()
            func Test(other: I) { ByReference.GetBoth(&super<I>.Area.X, &other.Area.Y) }
        }
        func Main() {
            let a = A()
            a.Test(a)
            Print(a.S.Area)
        }
        """, "1 2 0 0\n", WithLibrary);

    [Fact]
    public Task FieldsOfADefaultOnSuperAndOfADotNetPropertyThatRunsInsteadOfIt_StayApart() => AssertRunsAsync("""
        class Store { var Area: Area = Area() }
        interface Named {
            let S: Store
            var Area: Area
                get() = S.Area
                set(v) { S.Area = v }
        }
        class Own : Pane("w"), Named {
            override let S: Store = Store()
            func Test(other: Named) { ByReference.GetBoth(&super<Named>.Area.X, &other.Area.Y) }
        }
        func Main() {
            let w = Own()
            w.Test(w)
            Print("$w | ${w.S.Area}")
        }
        """, "get w.Area\nset w.Area 0 2 0 0\n0 2 0 0 | 1 0 0 0\n", WithLibrary);

    /// <summary>
    /// A class of the program inherits the property from a .NET class, for an interface of the program.
    /// </summary>
    [Theory]
    [InlineData("pane: Own, other: Named")]
    [InlineData("pane: Named, other: Own")]
    public Task FieldsOfADotNetPropertyAndOfTheInterfacePropertyItImplements_KeepBothChanges(string parameters) => AssertRunsAsync($$"""
        interface Named { var Area: Area }
        class Own : Pane("w"), Named { }
        func Fill({{parameters}}) { ByReference.GetBoth(&pane.Area.X, &other.Area.Y) }
        func Main() { let w = Own(); Fill(w, w) }
        """, "get w.Area\nset w.Area 1 2 0 0\n", WithLibrary);

    [Fact]
    public Task ManyFieldsPassedByReference_KeepEveryChange() => AssertRunsAsync("""
        func Main() {
            var a = Pane("a")
            var b = Pane("b")
            let frames = Arrays.Frames()
            ByReference.GetEight(
                &a.Area.X, &b.Area.X, &a.Area.Y, &a.Self.Area.Center.X, &frames[1].Inner.X, &a.Area.Corner.X, &b.Self.Area.Y, &frames[a.ToString().Length - 6].Inner.Y)
            Print("$a | $b | ${frames[1].Inner}")
        }
        """, """
        get a.Self
        get b.Self
        get a.Area
        get b.Area
        get Corner
        set Corner 6
        set b.Area 2 7 0 0
        set a.Area 1 3 4 6
        1 3 4 6 | 2 7 0 0 | 5 8 0 0

        """, WithLibrary);

    [Fact]
    public Task TwoFieldsOfElements_KeepBothChanges_WhetherOrNotTheElementIsTheSame() => AssertRunsAsync("""
        class Holder(var Area: Area, var Other: Area)
        func Main() {
            let frames = Arrays.Frames()
            var i = 0
            ByReference.GetBoth(&frames[i].Inner.X, &frames[i++].Inner.Y)
            ByReference.GetBoth(&frames[i].Inner.X, &frames[0].Inner.Center.X)
            Print("${frames[0].Inner} | ${frames[1].Inner}")
            let h = Holder(Area(), Area())
            ByReference.GetBoth(&h.Area.X, &h.Other.Y)
            ByReference.GetBoth(&h.Area.Y, &h.Area.Center.X)
            Print("${h.Area} | ${h.Other}")
        }
        """, """
        1 2 2 0 | 1 0 0 0
        1 1 2 0 | 0 2 0 0

        """, WithLibrary);

    [Fact]
    public Task CallThatChangesFields_YieldsItsValue_InsideAnExpressionAndAStruct() => AssertRunsAsync("""
        struct H(var F: Frame, let N: Int) {
            mutating func Fill(other: Frame): Int {
                var own = other
                ByReference.GetBoth(&F.Inner.X, &self.F.Inner.Y)
                return ByReference.Three(&F.Inner.X, &own.Inner.X, &F.Inner.Center.X) * 10 + own.Inner.X
            }
        }
        func Main() {
            var h = H(Frame(), 0)
            Print("${h.Fill(Frame())} ${h.F.Inner}")
            let frames = Arrays.Frames()
            var i = 1
            let total = ByReference.Three(&frames[0].Inner.X, &frames[i--].Inner.X, &frames[i].Inner.X) + ByReference.Add(&h.F.Inner.X, i)
            Print("$total ${frames[0].Inner} | ${frames[1].Inner}")
            // The inner call is an argument, so it has stored its copy back when the outer one reads it.
            Print(ByReference.Add(&h.F.Inner.X, ByReference.Add(&h.F.Inner.X, 10)))
        }
        """, "41 2 2 1 0\n6 2 0 0 0 | 1 0 0 0\n24\n", WithLibrary);

    [Fact]
    public Task FieldsOfPropertiesOfSelf_ArePassedByReference() => AssertRunsAsync("""
        class A {
            var Area: Area = Area()
            init {
                ByReference.GetBoth(&Area.X, &self.Area.Y)
                Swap(self)
            }
            func Swap(other: A) { ByReference.Swap(&Area.X, &other.Area.Y) }
        }
        func Main() { Print(A().Area) }
        """, "2 1 0 0\n", WithLibrary);

    [Fact]
    public Task FieldsOfSelfAndOfAnotherObject_ArePassedByReference_BeforeEveryPropertyIsAssigned() => AssertRunsAsync("""
        class A {
            var Area: Area = Area()
            let N: Int
            init() { N = 0 }
            init(other: A) {
                ByReference.GetBoth(&Area.X, &other.Area.Y)
                N = 1
            }
        }
        func Main() {
            let a = A()
            Print("${A(a).Area} | ${a.Area}")
        }
        """, "1 0 0 0 | 0 2 0 0\n", WithLibrary);

    [Fact]
    public void FieldOfAPropertyOfSelf_IsAnErrorBeforeThePropertyOrWhatItsAccessorsNeedIsAssigned() => AssertDiagnostics(WithLibrary, """
        class A {
            var Area: Area
            init(other: A) { ByReference.GetBoth(&other.Area.X, &Area.Y); Area = Area() }
        }
        class B {
            var Area: Area = Area()
                get() { Print(N); return field }
            let N: Int
            init(other: B) { ByReference.GetBoth(&other.Area.X, &Area.Y); N = 1 }
        }
        func Main() { }
        """,
        "SILK2143 3:58: Property 'Area' must be assigned before it is used",
        "SILK2144 9:58: 'Area' cannot be used until property 'N' is assigned");

    [Fact]
    public void PropertyThatIsNotAssigned_IsReportedOnce() => AssertDiagnostics(WithLibrary, """
        class A {
            var Area: Area
            let Name: String
            init { ByReference.GetBoth(&Area.X, &self.Area.Y); Name = ""; Area = Area() }
        }
        func Main() { }
        """,
        "SILK2143 4:33: Property 'Area' must be assigned before it is used");

    [Fact]
    public async Task ExceptionInTheCall_StoresNoFieldBack()
    {
        var result = await RunAsync("""
            func Main() {
                let w = Pane("w")
                ByReference.Fail(&w.Area.X)
            }
            """, options: WithLibrary);

        Assert.IsType<InvalidOperationException>(result.Exception);
        Assert.Equal("get w.Area\n", result.Output);
    }

    // ---- What cannot change ----

    [Theory]
    [InlineData("Traced().FixedPlace.X = 1", "SILK2087 2:21: Cannot change 'X' because property 'FixedPlace' has no setter")]
    [InlineData("Traced().InitPlace.X = 1", "SILK2087 2:20: Cannot change 'X' because property 'InitPlace' can only be set while the object is created")]
    [InlineData("Traced().HiddenPlace.X = 1", "SILK2087 2:22: Cannot change 'X' because the setter of property 'HiddenPlace' is private")]
    [InlineData("ByReference.Marshalled(&Traced().FixedPlace.X)", "SILK2087 2:45: Cannot change 'X' because property 'FixedPlace' has no setter")]
    [InlineData("SpotIndexer()[1].X = 1", "SILK2015 2:1: Changing a struct through a .NET indexer is not yet supported by the compiler")]
    [InlineData("ByReference.Marshalled(&SpotIndexer()[1].X)", "SILK2015 2:25: Changing a struct through a .NET indexer is not yet supported by the compiler")]
    [InlineData("AreaIndexer()[1].Corner.X = 1", "SILK2015 2:1: Changing a struct through a .NET indexer is not yet supported by the compiler")]
    public void DotNetStepThatMayNotChange_IsAnError(string statement, string error)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", error);

    [Fact]
    public void VariableThatIsNotAssigned_IsReportedOnce_WhenTheCallIsWrittenForEachCase() => AssertDiagnostics(WithLibrary, """
        func Main() {
            let v = Pane("v")
            let w = Pane("w")
            var n: Int
            let fixed: Int
            fixed = 1
            var area: Area
            ByReference.Three(&v.Area.X, &w.Area.Y, &n)
            ByReference.GetThree(&v.Area.X, &w.Area.Y, &fixed)
            ByReference.GetThree(&v.Area.X, &w.Area.Y, &area.X)
            ByReference.GetThree(&v.Area.X, &w.Area.Y, &area.Corner.X)
            var pane: Pane
            ByReference.GetBoth(&pane.Area.X, &pane.Area.Y)
        }
        """,
        "SILK2030 8:46: Variable 'n' must be assigned before it is used",
        "SILK2031 9:49: Cannot assign to 'fixed' because it is declared with 'let' and may already have been assigned",
        "SILK2030 10:49: Variable 'area' must be assigned before it is used",
        "SILK2030 13:26: Variable 'pane' must be assigned before it is used");
}
