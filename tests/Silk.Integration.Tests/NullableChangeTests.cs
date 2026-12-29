using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Programs corrected as the errors about changing a value that may be null advise, which <c>BinderNullableChangeTests</c> pins.
/// </summary>
public sealed class NullableChangeTests
{
    /// <summary>
    /// The advice of SILK2359: an assignment, or a check where that is no expression or its sum does not convert.
    /// </summary>
    [Fact]
    public Task IncrementOfASafeCall_Corrected() => AssertRunsAsync("""
        class Pixel(var Red: Byte, var N: Int)
        func Add(p: Pixel?) { p?.N += 1 }
        func Subtract(p: Pixel?, b: Bool) { when { b -> p?.N -= 1; else -> { } } }
        func Narrow(p: Pixel?) { if p != null { p.Red++ } }
        func Value(p: Pixel?): Int? { if p != null { return p.N++ }; return null }
        func Main() {
            let p = Pixel(1, 1)
            Add(p); Add(p); Add(null); Subtract(p, true); Subtract(null, true); Narrow(p); Narrow(null)
            Print("${Value(p)} ${Value(null) == null} ${p.N} ${p.Red}")
        }
        """, "2 true 3 2\n");

    /// <summary>
    /// The advice of SILK2360, with <c>!!</c> and, for a value that is smart-cast, after a null check.
    /// </summary>
    [Fact]
    public Task StructInANullable_Corrected() => AssertRunsAsync("""
        struct Inner(var M: Int)
        struct Counter(var Count: Int, var In: Inner?) { mutating func Up() { Count += 1 } }
        class W(var Pos: Counter?, var Next: W?) {
            func Get(): Counter? = Pos
            func Bare() { var m = Pos!!; m.Up(); Pos = m }
        }
        func Local() { var c: Counter? = Counter(1, null); var m = c!!; m.Count = 5; c = m; Print("${c?.Count}") }
        func Property(w: W) { var m = w.Pos!!; m.Count = 3; w.Pos = m }
        func Checked(p: Counter?): Int { if p != null { var m = p; m.Up(); return m.Count }; return 0 }
        func Safe(w: W?) { var m = w?.Next?.Pos!!; m.Up(); w?.Next?.Pos = m }
        func Parameter(p: Counter?): Int { var m = p!!; m.Up(); return m.Count }
        func Call(w: W): Int { var m = w.Get()!!; m.Count = 9; return m.Count }
        func Cast(a: Any?): Int { var m = (a as Counter?)!!; m.Up(); return m.Count }
        func Nested(w: W) { var m = w.Pos!!; var n = m.In!!; n.M = 7; m.In = n; w.Pos = m }
        func Main() {
            Local()
            let w = W(Counter(1, Inner(1)), null)
            let outer = W(null, w)
            Property(w); Safe(outer); w.Bare(); Nested(w)
            Print("${w.Pos?.Count} ${w.Pos?.In?.M} ${outer.Pos == null}")
            Print("${Parameter(w.Pos)} ${Call(w)} ${Cast(w.Pos)} ${w.Pos?.Count}")
            Print("${Checked(w.Pos)} ${Checked(null)}")
        }
        """, "5\n5 7 true\n6 9 6 5\n6 0\n");

    /// <summary>
    /// The advice in the notes of SILK2020 and SILK2021. The examples are those of the notes.
    /// </summary>
    [Fact]
    public Task NullableTarget_Corrected() => AssertRunsAsync("""
        class T(var Total: Int?, var S: String?, var Small: UInt8?) {
            func Bare() { Total = Total!! + 1; S = S!! + "x" }
            func Self(): T { Print("self"); return self }
        }
        func Safe(t: T?) { t?.Total = t?.Total!! + 1; t?.Total = t?.Total!! - 1 }
        func Main() {
            let t = T(1, "s", 1)
            let n: Int? = 2
            t.Bare(); Safe(t); Safe(null)
            t.Total = t.Total!! * (2 + 3)
            t.Total = t.Total!! - (-1)
            t.Total = t.Total!! + n!!
            t.S = t.S!! + n
            t.S = t.S!! + "${t.Total}"
            Print("${t.Total} ${t.S}")
            t.Small = (t.Small!! + 1).ToUInt8()
            let self1 = t.Self()
            self1.Total = (self1.Total ?? 0) + 1
            var count: Int? = null
            count = (count ?? 0) + 1
            if count != null { count = count!! + 1 }
            Print("${t.Small} ${t.Total} $count")
        }
        """, "13 sx213\nself\n2 14 2\n");

    /// <summary>
    /// An element that is assigned, and a field that <c>&amp;</c> passes, change the struct that they belong to. A <c>?[</c>, <c>?.</c> or
    /// <c>!!</c> helps only where they belong to an object or array, or where the error is another one.
    /// </summary>
    [Fact]
    public void ElementOrPassedFieldOfAStruct_IsCopied() => AssertDiagnostics(WithLibrary, """
        struct Held(var N: Int, var Cells: Cells, var Maybe: Cells?, var Text: System.Text.StringBuilder?)
        class W(var Cells: Cells?, var Spot: Spot?, var Held: Held?, var Next: W?)
        func F(w: W, cells: Cells?) {
            w.Cells[0] = 1
            w.Cells[0] += 1
            w.Cells[0]++
            if w.Cells != null { w.Cells[0] = 1 }
            cells[0] = 1
            w.Held.Cells[0] = 1
            Int.TryParse("1", &w.Spot.X)
            if w.Spot != null { Int.TryParse("1", &w.Spot.X) }
            Int.TryParse("1", &w.Spot.Start)
            w.Held.Maybe[0] = 1
            w.Held.Maybe!![0]++
        }
        func AboutNull(w: W, chars: System.Text.StringBuilder?) {
            Print(w.Cells[0])
            chars[0] = 'x'
            Int.TryParse("1", &w.Held.N)
            Int.TryParse("1", &w.Cells[0])
            Int.TryParse("1", &w.Held.Cells[0])
            Int.TryParse("1", &w.Next.Spot.X)
            w.Held.Text[0] = 'x'
        }
        func Main() { }
        """,
        [.. new[] { "4:5", "5:5", "6:5", "7:26" }.Select(static at => Copied(at, "w.Cells", "Cells?")),
        "SILK2360 8:5: Cannot change 'cells' in place because its type 'Cells?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy",
        Copied("9:5", "w.Held", "Held?"),
        Copied("10:24", "w.Spot", "Spot?"),
        Copied("11:44", "w.Spot", "Spot?"),
        "SILK2085 12:31: Cannot assign to 'Spot.Start' because it is a read-only field",
        Copied("13:5", "w.Held", "Held?"),
        Copied("14:5", "w.Held", "Held?"),
        "SILK2352 17:11: Cannot index a value of type 'Cells?' because it may be null; use '?[', '!!' or copy it into a 'let' local and check the copy",
        "SILK2352 18:5: Cannot index a value of type 'StringBuilder?' because it may be null; use '?[', '!!' or check for null first",
        "SILK2351 19:31: Cannot use 'N' on a value of type 'Held?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
        "SILK2352 20:24: Cannot index a value of type 'Cells?' because it may be null; use '?[', '!!' or copy it into a 'let' local and check the copy",
        "SILK2351 21:31: Cannot use 'Cells' on a value of type 'Held?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
        "SILK2351 22:31: Cannot use 'Spot' on a value of type 'W?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
        "SILK2351 23:12: Cannot use 'Text' on a value of type 'Held?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy"]);

    private static string Copied(string at, string value, string type)
        => $"SILK2360 {at}: Cannot change '{value}' in place because its type '{type}' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back";

    [Fact]
    public Task ElementOrPassedFieldOfAStruct_Corrected() => AssertRunsAsync("""
        struct Held(var N: Int, var Cells: Cells, var Maybe: Cells?)
        class W(var Cells: Cells?, var Spot: Spot?, var Held: Held?)
        func Checked(cells: Cells?): Int { if cells != null { var m = cells; m[0] = 9; return m[0] }; return 0 }
        func Main() {
            let w = W(Cells(), Spot(1), Held(1, Cells(), Cells()))
            var cells = w.Cells!!; cells[0] = 1; cells[0] += 4; cells[0]++; w.Cells = cells
            var held = w.Held!!; held.Cells[1] = 7; var maybe = held.Maybe!!; maybe[0] = 8; held.Maybe = maybe; w.Held = held
            var spot = w.Spot!!; Int.TryParse("12", &spot.X); w.Spot = spot
            Print("${w.Cells?[0]} ${w.Held?.Cells?[1]} ${w.Held?.Maybe?[0]} ${w.Spot?.X} ${Checked(w.Cells)} ${w.Cells?[0]}")
        }
        """, "6 7 8 12 9 6\n", WithLibrary);
}
