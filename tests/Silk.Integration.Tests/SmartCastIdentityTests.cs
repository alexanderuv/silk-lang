using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Which object a smart-cast value of a struct is: a test never changes that (rules 6.4.1 and 7.12.2). Converted to a type that
/// its object has as a reference type, the value is the object that was tested, and used as the struct it is a copy.
/// </summary>
public sealed class SmartCastIdentityTests
{
    private const string Types = """
        interface Counted {
            func Inc(): Int
            func Get(): Int
            func Same(): Counted { if self is Counter { return self }; return self }
            func Raise() { if self is Counter { Bump(self) } }
        }
        interface Named { func Name(): String = "n" }
        struct Counter(var N: Int) : Counted, Named {
            override mutating func Inc(): Int { N += 1; return N }
            override func Get(): Int = N
        }
        struct Hidden(var N: Int) : Counted {
            override mutating func Inc(): Int { N += 1; return N }
            override func Get(): Int = N
        }
        open class Base(let Kept: Counted)
        class Holder(let Value: Counted, let Maybe: Any?) : Base(Value) {
            func BumpValue() { if Value is Counter { Bump(Value) } }
            func BumpMaybe() { if Maybe is Counter { BumpAny(Maybe) } }
        }
        class Derived : Base { init(c: Any) : super(c is Counter ? c : Counter(100)) { } }
        func Bump(c: Counted) { c.Inc() }
        func BumpAny(v: Any?) { if v is Counted { Bump(v) } }
        func BumpBoth(first: Counted, second: Counted? = null) { first.Inc(); second?.Inc() }
        func Pass(c: Counted): Counted { if c !is Counter { return c }; return c }
        func PassAny(v: Any): Any = v is Counter ? v : "none"

        """;

    /// <summary>
    /// Runs <paramref name="code"/> with a box <c>c</c> of a <c>Counter(1)</c>, which it changes once unless it says otherwise.
    /// </summary>
    private static Task AssertCountAsync(string code, int count = 2)
        => AssertRunsAsync($$"""
            {{Types}}
            func Use(c: Counted, v: Any, n: Any?, m: Counted?, other: Counted, b: Bool) { {{code}} }
            func Main() {
                let c: Counted = Counter(1)
                Use(c, c, c, c, Counter(50), true)
                Print(c.Get())
            }
            """, $"{count}\n");

    [Theory]
    [InlineData("if c is Counter { Bump(c) }")]
    [InlineData("if c !is Counter { return }; Bump(c)")]
    [InlineData("if v is Counter { Bump(v) }")]
    [InlineData("if v is Counter { BumpAny(v) }")]
    [InlineData("if n is Counter { Bump(n) }")]
    [InlineData("if m is Counter { Bump(m) }")]
    [InlineData("if v is Counted && v is Counter { Bump(v) }")]
    [InlineData("if v is Counter && v is Counted { Bump(v) }")]
    [InlineData("if v is Counter && v is Named { Bump(v) }")]
    [InlineData("v as Counter; Bump(v)")]
    [InlineData("if c is Counter { let d: Counted = c; d.Inc() }")]
    [InlineData("if c is Counter { let d: Any? = c; BumpAny(d) }")]
    [InlineData("if c is Counter { var d = other; d = c; d.Inc() }")]
    [InlineData("Bump(Pass(c))")]
    [InlineData("BumpAny(PassAny(c))")]
    [InlineData("Bump(c.Same())")]
    [InlineData("c.Raise()")]
    [InlineData("when c { is Counter -> Bump(c); else -> { } }")]
    [InlineData("when { c is Counter -> Bump(c); else -> { } }")]
    [InlineData("Bump(when c { is Counter -> c; else -> other })")]
    public Task ConvertedValue_IsTheTestedObject(string code) => AssertCountAsync(code);

    [Theory]
    [InlineData("BumpBoth(c)")]
    [InlineData("BumpBoth(other, c)")]
    [InlineData("BumpBoth(second: c, first: other)")]
    [InlineData("let all = System.Collections.ArrayList(c.Get()); all.Add(1); let array = all.ToArray(); array[0] = c; BumpAny(array[0])")]
    [InlineData("let list = System.Collections.ArrayList(); list.Add(c); BumpAny(list[0])")]
    [InlineData("Holder(c, null).BumpValue()")]
    [InlineData("Holder(other, c).BumpMaybe()")]
    [InlineData("Bump(Derived(c).Kept)")]
    public Task Argument_IsTheTestedObject(string code) => AssertCountAsync($"if c is Counter {{ {code} }}");

    [Theory]
    [InlineData("(c as Counted).Inc()")]
    [InlineData("(c as? Counted)?.Inc()")]
    [InlineData("(c as Any as Counted).Inc()")]
    [InlineData("(c as Any? as? Counted)?.Inc()")]
    [InlineData("(c as Counted?)!!.Inc()")]
    public Task Cast_GivesTheTestedObject(string code) => AssertCountAsync($"if c is Counter {{ {code} }}");

    [Theory]
    [InlineData("Bump(b ? c : other)")]
    [InlineData("Bump(b ? c : Counter(9))")]
    [InlineData("Bump(b ? c : c)")]
    [InlineData("Bump(if b { Print(\"x\".Length == 1 ? \"\" : \"y\"); c } else { Counter(9) })")]
    [InlineData("Bump(when b { true -> c; else -> Counter(9) })")]
    [InlineData("Bump(b ? (b ? c : Counter(8)) : Counter(9))")]
    [InlineData("BumpAny(b ? c : null)")]
    [InlineData("let d: Counted? = !b ? null : c; d?.Inc()")]
    [InlineData("Bump((b ? c : null) ?? other)")]
    [InlineData("Bump((b ? c : null) ?? Counter(9))")]
    [InlineData("Bump((b ? c : null)!!)")]
    public Task Branch_IsTheTestedObject(string code)
        => AssertRunsAsync($$"""
            {{Types}}
            func Use(c: Counted, other: Counted, b: Bool) { if c is Counter { {{code}} } }
            func Main() { let c: Counted = Counter(1); Use(c, Counter(50), true); Print("n=${c.Get()}") }
            """, code.Contains("Print", StringComparison.Ordinal) ? "\nn=2\n" : "n=2\n");

    [Theory]
    [InlineData("BumpAny(n)")]
    [InlineData("BumpAny(n!!)")]
    [InlineData("Bump(n!!)")]
    [InlineData("Bump(n ?? other)")]
    [InlineData("Bump(n ?? Counter(9))")]
    [InlineData("BumpAny(n ?? null)")]
    [InlineData("BumpAny((n ?? Counter(9)) as Any)")]
    [InlineData("(n as Counted?)?.Inc()")]
    [InlineData("(n as? Counted)?.Inc()")]
    [InlineData("(n as Counted).Inc()")]
    [InlineData("if n != null { Bump(n) }")]
    [InlineData("n!!; Bump(n)")]
    public Task ValueThatMayBeNull_IsTheTestedObject(string code) => AssertCountAsync($"if n is Counter? {{ {code} }}");

    /// <summary>
    /// A value that is used as the struct, or cast to it, is a copy, also where it is converted afterwards.
    /// </summary>
    [Theory]
    [InlineData("var k = c; k.Inc()")]
    [InlineData("let k = c; Bump(k)")]
    [InlineData("let k: Counter = c; Bump(k)")]
    [InlineData("Bump(c as Counter)")]
    [InlineData("Bump((c as Counter) as Counted)")]
    [InlineData("Bump((c as Counter?) ?? Counter(9))")]
    [InlineData("BumpAny(c as? Counter)")]
    [InlineData("Bump(b ? c as Counter : other)")]
    [InlineData("let k = b ? c : Counter(9); Bump(k)")]
    public Task ValueUsedAsTheStruct_IsACopy(string code) => AssertCountAsync($"if c is Counter {{ {code} }}", 1);

    /// <summary>
    /// Every conversion gives one object, also where the code around it branches, loops or jumps, and where the types are those of .NET.
    /// </summary>
    [Fact]
    public Task Conversion_KeepsTheObject()
        => AssertRunsAsync("""
            import System
            interface Counted { func Get(): Int }
            interface Wide : Counted { }
            struct Counter(var N: Int) : Wide { override func Get(): Int = N }
            class Box { let Of: Counted?; init(value: Any) { if value is Counter { Of = value } else { Of = null } } }
            func Same(a: Any?, b: Any?): Bool = Object.ReferenceEquals(a, b)
            func Jump(v: Any, b: Bool): Any { if v !is Counter { return 0 }; let r: Any = b ? v : return 1; return r }
            func Loop(v: Any): Any { for i in 0...3 { if v is Counter { let d: Any = if i == 1 { v } else { continue }; return d } }; return 0 }
            func Or(n: Any?, m: Any?): Any? { if n is Counter? && m is Counter? { return n ?? m ?? Counter(7) }; return 0 }
            func Pick(n: Any?, m: Any, b: Bool): Any? { if n is Counter? && m is Counter { return b ? n : m }; return 0 }
            func Day(v: Any): Bool { if v is DayOfWeek { let e: Enum = v; let c: IComparable = v; return Same(e, v) && Same(c, v) }; return false }
            func Late(v: Wide): Counted { let d: Counted; if v is Counter { d = v } else { d = Counter(0) }; return d }
            func Default(v: Any, w: Any = 0): Bool = v is Int && Same(v, v) && !Same(v, w)
            func Main() {
                let v: Any = Counter(1)
                let w: Wide = Counter(2)
                Print("${Same(Jump(v, true), v)} ${Jump(v, false)} ${Same(Loop(v), v)}")
                Print("${Same(Or(v, w), v)} ${Same(Or(null, w), w)} ${Or(null, null)}")
                Print("${Same(Pick(v, w, true), v)} ${Same(Pick(v, w, false), w)} ${Pick(null, w, true)}")
                Print("${Day(DayOfWeek.Friday)} ${Same(Late(w), w)} ${Default(5)} ${Same(Box(v).Of, v)}")
                if w is Counter { Print("${w == w} ${w == Counter(2)} ${w != v} ${v == w} ${Same(w, w)}") }

                // A value that no object holds is boxed each time.
                let n: Counter? = Counter(4)
                if n != null { Print("${Same(n, n)} ${Same(n ?? w, n)} ${n ?? w}") }
            }
            """, "true 1 true\ntrue true Counter(N=7)\ntrue true null\ntrue true true true\ntrue true true false true\nfalse false Counter(N=4)\n");

    /// <summary>
    /// The method that gives the text of a formattable struct may change it, and does so in the object, as without the test.
    /// </summary>
    [Fact]
    public Task Text_IsThatOfTheTestedObject()
        => AssertRunsAsync("""
            import System
            struct Text(var N: Int) : IFormattable {
                override mutating func ToString(format: String?, provider: IFormatProvider?): String { N += 1; return "t$N" }
            }
            func Main() {
                let f: Any = Text(0)
                Print(f)
                if f is Text {
                    Print(f)
                    Print("$f")
                    Print("" + f)
                    Print("${f as Text} ${f as Text}")
                    let copy = f
                    Print("$copy $copy")
                }
                let n: Any? = f
                if n is Text? { Print(n); Print("$n ${n!!} ${n ?? "none"} ${n as Text?}") }
                Print(f)
            }
            """, "t1\nt2\nt3\nt4\nt5 t5\nt5 t5\nt5\nt6 t7 t8 t9\nt9\n");

    /// <summary>
    /// The value is read once, and a member that the struct has only for the interface runs on the object.
    /// </summary>
    [Fact]
    public Task MemberOfTheDeclaredType_RunsOnTheObject()
        => AssertRunsAsync("""
            interface Counted { func Inc(): Int }
            struct Hidden(var N: Int) : Counted { override mutating func Counted.Inc(): Int { N += 1; return N } }
            func Main() {
                let c: Counted? = Hidden(1)
                if c is Hidden { c.Inc() }
                if c is Hidden? { c?.Inc(); Print(c!!.Inc()) }
            }
            """, "4\n");

    /// <summary>
    /// What is assigned only where a value is there, or only where it is null, is still followed (rule 6.7.1), and the object is kept.
    /// </summary>
    [Fact]
    public Task Assignment_IsFollowedByWhetherTheObjectIsNull()
        => AssertRunsAsync("""
            interface Counted { func Get(): Int }
            struct Counter(var N: Int) : Counted { override func Get(): Int = N; func Plus(x: Int): Int = N + x }
            func Same(a: Any?, b: Any?): Bool = System.Object.ReferenceEquals(a, b)
            func Present(c: Any, b: Bool): Int { if c !is Int { return 0 }; let x: Int; let n = (if b { x = 3; c } else { null }) ?? return -1; return n + x }
            func PresentOrNull(n: Any?, b: Bool): Int { if n !is Int? { return 0 }; let x: Int; let v = (if b { x = 3; n } else { null }) ?? return -1; return v + x }
            func PresentObject(c: Any, b: Bool): Bool { if c !is Counter { return false }; let x: Int; let v: Any = (if b { x = 3; c } else { null }) ?? return false; return Same(v, c) && x == 3 }
            func Absent(c: Any, s: String, b: Bool): Int { if c !is Int { return 0 }; let x: Int; return (b && Int.TryParse(s, &x) ? null : c) ?? x }
            func AbsentObject(c: Any, b: Bool): Any { if c !is Counter { return 0 }; let x: Int; let v: Any = (b && Int.TryParse("3", &x) ? null : c) ?? Counter(x); return v }
            func Called(c: Any, b: Bool): Int? { if c !is Counter { return null }; let x: Int; return (b && Int.TryParse("5", &x) ? c : null)?.Plus(x) }
            func Asserted(c: Any, b: Bool): Int { if c !is Int { return 0 }; let x: Int; let v: Any = (if b { x = 3; c } else { null })!!; return Same(v, c) ? x : 0 }
            func Main() {
                let c: Any = Counter(1)
                Print("${Present(4, true)} ${Present(4, false)} ${PresentOrNull(4, true)} ${PresentOrNull(null, true)}")
                Print("${PresentObject(c, true)} ${PresentObject(c, false)}")
                Print("${Absent(1, "5", true)} ${Absent(1, "a", true)} ${AbsentObject(c, true)} ${Same(AbsentObject(c, false), c)}")
                Print("${Called(c, true)} ${Called(c, false)} ${Asserted(1, true)}")
            }
            """, "7 -1 7 -1\ntrue false\n5 1 Counter(N=3) true\n6 null 3\n");
}
