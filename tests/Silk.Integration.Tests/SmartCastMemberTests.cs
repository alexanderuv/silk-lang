using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// What the members of a smart-cast value of a struct run on: one that the value had before the test runs on the object, with the
/// same effect as without the test, and one that only the struct has runs on a copy (rule 7.12.2).
/// </summary>
public sealed class SmartCastMemberTests
{
    private const string Types = """
        struct Point(var X: Int) { mutating func Move(): Int { X += 1; return X } }
        interface Base { func Reset(): Int }
        interface Counted : Base {
            func Inc(): Int
            func Get(): Int
            func Plus(n: Int, m: Int = 1): Int
            func Next(n: Int = Inc()): Int
            var P: Int
            var At: Point
            let Last: Int
            func Twice(): Int { Inc(); return Inc() }
            func OfSelf(): Int { return self is Counter ? self.Inc() : 0 }
            func OfSelfUntested(): Int { return Inc() }
        }
        interface Raiser { func Raise(): Int { return (self as? Counted)?.Inc() ?? 0 }; var Q: Int get() = Raise() set(v) { Raise() } }
        struct Counter(var N: Int) : Counted, Raiser {
            override var P: Int get() = N mutating set(v) { N = v }
            override var At: Point = Point(0)
            override let Last: Int = 1
            override mutating func Reset(): Int { N = 0; return N }
            override mutating func Inc(): Int { N += 1; return N }
            override func Get(): Int = N * 100 + At.X
            override mutating func Plus(n: Int, m: Int): Int { N += n * m; return N }
            override func Next(n: Int): Int = N * 1000 + n
            override func ToString(): String = "c$N"
            override func Equals(other: Any?): Bool = other is Int && other == N
            override func GetHashCode(): Int = N
            mutating func Own(): Int { N += 1; return N }
        }
        class Holder(let Value: Counted, let Maybe: Any?)
        class Outer(let In: Holder)
        func Bump(c: Counted): Int = c.Inc()

        """;

    private const string Parameters = "c: Counted, r: Raiser, m: Counted?, h: Holder, o: Outer, d: Counted, b: Bool";

    /// <summary>
    /// Runs <paramref name="code"/> with and without <paramref name="test"/>, each time with a <c>Counter(1)</c> that every value holds
    /// but <c>d</c>, and checks that it prints the same, and leaves the same object.
    /// </summary>
    private static Task AssertSameAsync(string test, string code, string expected)
        => AssertRunsAsync($$"""
            {{Types}}
            func Without({{Parameters}}) { {{code}} }
            func With({{Parameters}}) { if {{test}} { {{code}} } else { Print("no") } }
            func Main() {
                for i in 0..<2 {
                    let c: Counted = Counter(1)
                    let r = c as Raiser
                    let h = Holder(c, c)
                    if i == 0 { Without(c, r, c, h, Outer(h), Counter(5), true) } else { With(c, r, c, h, Outer(h), Counter(5), true) }
                    Print("n=${c.Get()}")
                }
            }
            """, $"{expected}\n{expected}\n");

    [Theory]
    [InlineData("c.Inc()", "n=200")]
    [InlineData("Print(c.Inc() + c.Inc())", "5\nn=300")]
    [InlineData("c.Reset()", "n=0")]
    [InlineData("c.Twice()", "n=300")]
    [InlineData("c.OfSelf()", "n=200")]
    [InlineData("c.OfSelfUntested()", "n=200")]
    [InlineData("c.Plus(3)", "n=400")]
    [InlineData("Print(c.Plus(Bump(c)))", "4\nn=400")]
    [InlineData("Print(c.Plus(m: Bump(c), n: Bump(c)))", "9\nn=900")]
    [InlineData("Print(c.Plus(b ? Bump(c) : 0, b ? 2 : 1))", "6\nn=600")]
    [InlineData("Print(c.Next())", "2002\nn=200")]
    [InlineData("Print(c.Next(Bump(c)))", "2002\nn=200")]
    [InlineData("Print(\"${c.Get()} ${c.P} ${c.Last} ${c.At}\")", "100 1 1 Point(X=0)\nn=100")]
    [InlineData("c.P = 7", "n=700")]
    [InlineData("c.P = Bump(c) + 1", "n=300")]
    [InlineData("c.P += 2", "n=300")]
    [InlineData("c.P += Bump(c)", "n=300")]
    [InlineData("c.P++; Print(c.P--); Print(++c.P)", "2\n2\nn=200")]
    [InlineData("c.At = Point(4)", "n=104")]
    [InlineData("c.At.X = 3; c.At.X += 1; c.At.X++; Print(c.At.Move())", "6\nn=106")]
    [InlineData("Print(\"${c.ToString()} ${c.Equals(1)} ${c.Equals(2)} ${c.GetHashCode()} ${c.GetType().Name}\")", "c1 true false 1 Counter\nn=100")]
    [InlineData("Print(\"${c === c} ${c !== c} ${c === d} ${m === c} ${c === null} ${null !== c}\")", "true false false true false true\nn=100")]
    [InlineData("var f = 0; while c.Inc() < 5 { f++ }; Print(f)", "3\nn=500")]
    [InlineData("(c).Inc()", "n=200")]
    public Task MemberOfTheDeclaredType_RunsOnTheObject(string code, string expected)
        => AssertSameAsync("c is Counter", code, expected);

    /// <summary>
    /// The value comes from a parameter, a chain of <c>let</c> properties, a safe call, a branch or <c>??</c>, and is tested in other ways.
    /// </summary>
    [Theory]
    [InlineData("r is Counter", "Print(r.Raise()); Print(r.Q); r.Q = 1; r.Q += 1", "2\n3\nn=600")]
    [InlineData("m is Counter?", "m?.Inc(); Print(m?.P); m?.P = 9; m?.P += 1; m?.At = Point(2); m!!.Inc()", "2\nn=1102")]
    [InlineData("m is Counter?", "Print(m?.Twice()); Print(m?.Plus(m!!.Inc(), 2))", "3\n12\nn=1200")]
    [InlineData("h.Value is Counter", "h.Value.Inc(); h.Value.P += 1; h.Value.At.X = 1", "n=301")]
    [InlineData("o.In.Value is Counter", "o.In.Value.Inc(); o.In.Value.P++; o.In.Value.At.X = c.At.X + 1", "n=301")]
    [InlineData("c is Counter && d is Counter", "(b ? c : d).Inc(); (!b ? c : d).Inc(); Print(d.P); Print((b ? c : d) === c)", "6\ntrue\nn=200")]
    [InlineData("c is Counter", "(b ? c : Counter(9)).Inc(); (b ? d : c).Inc(); (when b { true -> c; else -> d }).P = 4", "n=400")]
    [InlineData("c is Counter", "(if b { Print(\"\"); c } else { Counter(9) }).P += 4; let e: Counter? = null; (e ?? c).Inc()", "\nn=600")]
    [InlineData("m is Counter?", "(m ?? d).Inc(); (m ?? Counter(9)).P = 5; (b ? m : null)?.Inc()", "n=600")]
    [InlineData("m is Counter", "m!!.Inc(); m?.Inc()", "n=300")]
    [InlineData("!(c !is Counter)", "c.Inc()", "n=200")]
    public Task Value_IsTheObjectWhereverItComesFrom(string test, string code, string expected) => AssertSameAsync(test, code, expected);

    /// <summary>
    /// Where a value is narrowed twice, the members of every reference type that is proved for it run on the object.
    /// </summary>
    [Fact]
    public Task Value_NarrowedTwice()
        => AssertRunsAsync($$"""
            {{Types}}
            func First(v: Any) { if v is Counted && v is Counter { v.Inc(); v.P += 1; Print(v === v) } }
            func Last(v: Any?) { if v is Counter && v is Counted { v.Inc(); v.Twice() } }
            func Both(v: Any) { if v is Raiser { if v is Counter { v.Raise() } } }
            func Asserted(v: Any) { v as Counted; if v is Counter { v.Inc() } }
            func Branches(c: Counted, r: Raiser, b: Bool) { if c is Counter && r is Counter { (b ? c : r).Twice(); (b ? r : c).Raise() } }
            func Subject(v: Any) { when v { is Counted -> { when v { is Counter -> v.Inc(); else -> { } } }; else -> { } } }
            func Main() {
                let c: Counted = Counter(1)
                First(c); Print(c.P)
                Last(c); Print(c.P)
                Both(c); Print(c.P)
                Asserted(c); Print(c.P)
                Subject(c); Print(c.P)
                Branches(c, c as Raiser, true); Print(c.P)
            }
            """, "true\n3\n6\n7\n8\n9\n12\n");

    /// <summary>
    /// What only the struct has runs on a copy, and so does a copy that the program makes.
    /// </summary>
    [Fact]
    public Task MemberOfTheStructAlone_RunsOnACopy()
        => AssertRunsAsync($$"""
            {{Types}}
            struct Twin(var N: Int) : Base {
                override mutating func Base.Reset(): Int { N = 0; return N }
                func Reset(): Int = N
            }
            func Copies(c: Counted) {
                if c !is Counter { return }
                var k = c; k.Inc(); k.P = 8; k.Own()
                var a = c as Counter; a.Inc()
                Print("$k $a ${c.Copy(N: 3)} ${c.P} ${c.N}")
            }
            func Own(b: Base) { if b is Twin { Print("${b.Reset()} ${(b as Base).Reset()} ${b.N}") } }
            func Main() { Copies(Counter(1)); Own(Twin(6)) }
            """, "c9 c2 c3 1 1\n6 0 0\n");

    /// <summary>
    /// .NET says nothing about what changes its structs, so a change that a copy would lose is one without an error.
    /// </summary>
    [Fact]
    public Task DotNetStruct_RunsOnTheObject()
        => AssertRunsAsync("""
            import System.Text.Json
            import System.Collections
            import System.Collections.Specialized
            import System
            func Count(e: IEnumerator): Int {
                if e !is JsonElement.ArrayEnumerator { return -1 }
                var n = 0
                while e.MoveNext() { n++; Print(e.Current) }
                e.Reset()
                while e.MoveNext() { n++ }
                return n
            }
            func Day(d: IComparable): String = d is DayOfWeek ? "${d.CompareTo(DayOfWeek.Friday)} ${d.ToString()} ${d.GetHashCode()} ${d.Equals(DayOfWeek.Friday)}" : ""
            func Entry(v: Any): String = v is DictionaryEntry ? "${v.Equals(v)} ${v.GetType().Name}" : ""
            func Number(v: IComparable): String = v is Int ? "${v.CompareTo(3)} ${v.ToString()} ${v.Equals(4)}" : ""
            func Main() {
                Print(Count(JsonDocument.Parse("[1,2]").RootElement.EnumerateArray()))
                Print(Day(DayOfWeek.Friday))
                Print(Entry(DictionaryEntry("a", 1)))
                Print(Number(4))
            }
            """, "1\n2\n4\n0 Friday 5 true\ntrue DictionaryEntry\n1 4 true\n");

    /// <summary>
    /// In the body of a struct, a stored property is used through its field, which is the one of the object.
    /// </summary>
    [Fact]
    public Task StoredProperty_IsThatOfTheObjectInTheBodyOfTheStruct()
        => AssertRunsAsync("""
            struct Point(var X: Int) { mutating func Move() { X += 1 } }
            interface Placed { var N: Int; var At: Point }
            struct Place(override var N: Int, override var At: Point) : Placed {
                func Take(other: Placed) {
                    if other is Place { other.N = 3; other.N += 1; other.N++; other.At.Move(); other.At.X += 1; other.At = Point(other.At.X * 2) }
                }
            }
            func Main() { let p: Placed = Place(1, Point(1)); Place(0, Point(0)).Take(p); Print("${p.N} ${p.At}") }
            """, "5 Point(X=6)\n");

    /// <summary>
    /// The struct and its interface are in another assembly, one of Silk or of another language.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StructOfALibrary_RunsOnTheObject(bool isOfAnotherLanguage)
    {
        const string Source = """
            public interface Counted {
                func Inc(): Int
                var P: Int
                func Twice(): Int { Inc(); return Inc() }
                func Plus(n: Int, m: Int = 2): Int
                func Hidden(): Int
            }
            public struct Counter(override var P: Int) : Counted {
                override mutating func Inc(): Int { P += 1; return P }
                override mutating func Plus(n: Int, m: Int): Int { P += n * m; return P }
                override mutating func Counted.Hidden(): Int { P += 1000; return P }
            }
            func Main() { }
            """;
        using var library = isOfAnotherLanguage ? SilkLibrary.OfAnotherLanguage("counters", Source) : new SilkLibrary("counters", Source);
        await AssertRunsAsync($$"""
            func Without(c: Counted, m: Counted?) { c.Inc(); c.P += 1; c.Twice(); c.Plus({{(isOfAnotherLanguage ? "2, 2" : "2")}}); c.Hidden(); m?.Inc(); Print("${c.P} ${c === m}") }
            func With(c: Counted, m: Counted?) {
                if c is Counter && m is Counter? { c.Inc(); c.P += 1; c.Twice(); c.Plus({{(isOfAnotherLanguage ? "2, 2" : "2")}}); c.Hidden(); m?.Inc(); Print("${c.P} ${c === m}") }
            }
            func Main() { let c: Counted = Counter(0); Without(c, c); let d: Counted = Counter(0); With(d, d); Print(d.P) }
            """, "1009 true\n1009 true\n1009\n", library.Options);
    }

    /// <summary>
    /// An indexer, a struct in a property, and a public member beside the explicit implementation of the one in the interface, which
    /// only the struct has.
    /// </summary>
    [Fact]
    public Task DotNetStruct_WithIndexerAndExplicitMember()
        => AssertRunsAsync("""
            import System
            func Without(s: ILedger, m: ILedger?) {
                s[1] = "a"; s[1] += "b"; m?[2] = s[1] + "c"; s.Area.X = 4; s.Area.X += 1
                Print("${s[0]} ${m?[3]} ${s.Use()} ${s.Uses} ${s.Area.X} ${s.UseTwice()} ${s.Uses}")
            }
            func With(s: ILedger, m: ILedger?) {
                if s !is Ledger || m !is Ledger? { return }
                s[1] = "a"; s[1] += "b"; m?[2] = s[1] + "c"; s.Area.X = 4; s.Area.X += 1
                Print("${s[0]} ${m?[3]} ${s.Use()} ${s.Uses} ${s.Area.X} ${s.UseTwice()} ${s.Uses}")
            }
            func Main() {
                let a: ILedger = Ledger()
                Without(a, a)
                let b: ILedger = Ledger()
                With(b, b)
            }
            """, "a1b1c0 a1b1c3 1 1 5 3 3\na1b1c0 a1b1c3 1 1 5 101 1\n", WithLibrary);

    /// <summary>
    /// Two fields of a struct in a property, passed by reference in one call, are of one object where the values are, whichever is tested.
    /// </summary>
    [Theory]
    [InlineData("true")]
    [InlineData("a is Place")]
    [InlineData("b is Place")]
    [InlineData("a is Place && b is Place")]
    public Task FieldsPassedByReference_KeepBothChanges(string test)
        => AssertRunsAsync($$"""
            import System
            interface Placed { var Area: Area }
            struct Place(override var Area: Area) : Placed
            func Fill(a: Placed, b: Placed) { if {{test}} { ByReference.GetBoth(&a.Area.X, &b.Area.Y) } }
            func FillLedgers(a: ILedger, b: ILedger) { if a is Ledger { ByReference.GetBoth(&a.Area.X, &b.Area.Y) } }
            func Main() {
                let p: Placed = Place(Area())
                Fill(p, p)
                let s: ILedger = Ledger()
                FillLedgers(s, s)
                Print("${p.Area.X} ${p.Area.Y} ${s.Area.X} ${s.Area.Y}")
            }
            """, "1 2 1 2\n", WithLibrary);

    /// <summary>
    /// The static types still decide which overload is chosen, and how numbers are compared (rule 5.5.4).
    /// </summary>
    [Fact]
    public Task Test_ChangesWhatTheTypeDecides()
        => AssertRunsAsync("""
            func Kind(v: Any): String = "any"
            func Kind(v: Int): String = "int"
            func Main() {
                let a: Any = 1
                let b: Any = 1L
                Print("${a == b} ${Kind(a)}")
                if a is Int && b is Long { Print("${a == b} ${Kind(a)}") }
            }
            """, "false any\ntrue int\n");

    /// <summary>
    /// A public member of a .NET struct that differs from the one of the interface in its type or accessors, or hides one of <c>Any</c>,
    /// is not the one that the value had. A setter that the interface has is, also without a getter.
    /// </summary>
    [Fact]
    public Task DotNetMemberOfTheStructAlone_RunsOnACopy()
        => AssertRunsAsync("""
            import System
            func Main() {
                let s: ILedger = Ledger()
                if s is Ledger {
                    s.Start = 5
                    Print("${s.Describe()} ${s.Describe()} ${s.ToString()} ${s.ToString()} ${s.Start} ${s.Start} ${s.Uses} ${(s as ILedger).Describe()}")
                }
                let i: ICaption = Caption()
                let a: Any = Caption()
                if i is Caption && a is Caption { Print("${i.ToString()} ${i.ToString()} ${a.ToString()} ${a.ToString()}") }
            }
            """, "use 6 use 6 text 6 text 6 6 6 5 of the interface\nlabel 1 label 2 label 1 label 1\n", WithLibrary);

    [Fact]
    public void DotNetSetterOfTheStructAlone_IsAnError()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            func F(s: ILedger) { if s is Ledger {
            s.Uses = 1
            s.Uses += 1
            s.Uses++
            s.Start += 1
            } }
            func Main() { }
            """,
            [.. new[] { "3:3: Cannot change 'Uses'", "4:3: Cannot change 'Uses'", "5:3: Cannot change 'Uses'", "6:3: Cannot change 'Start'" }
                .Select(static error => $"SILK2087 {error} because 's' is a parameter; copy it into a 'var' first")]);
}
