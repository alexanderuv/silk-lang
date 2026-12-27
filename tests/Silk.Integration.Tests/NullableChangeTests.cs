using static Silk.Testing.ProgramRunner;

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
}
