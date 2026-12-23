using System.Reflection;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Properties, <c>init</c> blocks and constructors in the body of a struct, which work as in a class
/// (section 4.2), and what the generated members do with the properties (rules 4.4.5 and 4.4.8).
/// </summary>
public sealed class StructBodyTests
{
    /// <summary>
    /// A struct whose accessors print when they run. Only one of its setters changes it.
    /// </summary>
    private const string Gauge = """

        struct Gauge(var Level: Int) {
            var Percent: Int
                get() { Print("get $Level"); return Level * 10 }
                mutating set(value) { Print("set $value"); Level = value / 10 }
            var Alarm: Int
                get() { Print("alarm of $Level"); return Level }
                set(value) { Print("alarm $value at $Level") }
        }
        func F(): Int { Print("value"); return 70 }
        """;

    private static Task AssertGaugeTraceAsync(string statements, string trace, string declarations = "")
        => AssertRunsAsync($"func Main() {{\n{statements}\n}}\n{declarations}{Gauge}", $"{trace.Replace(", ", "\n", StringComparison.Ordinal)}\n");

    // ---- Properties ----

    [Fact]
    public Task StoredProperties_AreInitialized_AndCanBeAssigned() => AssertRunsAsync("""
        struct Counter(let Start: Int) {
            var Count: Int = Start * 2
            let Name = "c$Start"
            var Total: Long = 1
            func Sum(): Long = Count + self.Total
            mutating func Up() { Count += 1; self.Total = Total + Count }
        }
        func Main() {
            var c = Counter(2)
            Print("${c.Count} ${c.Name} ${c.Sum()}")
            c.Count = 10
            c.Up()
            c.Total++
            let copy = c
            c.Count = 0
            Print("${copy.Count} ${copy.Total} ${copy.Sum()} ${c.Count}")
        }
        """, "4 c2 5\n11 13 24 0\n");

    [Theory]
    [InlineData("var g = Gauge(3); Print(g.Percent)", "get 3, 30")]
    [InlineData("var g = Gauge(3); g.Percent = F(); Print(g.Level)", "value, set 70, 7")]
    [InlineData("var g = Gauge(3); g.Percent += F(); Print(g.Level)", "get 3, value, set 100, 10")]
    [InlineData("var g = Gauge(3); Print(g.Percent++); Print(++g.Percent)", "get 3, set 31, 30, get 3, set 31, 31")]
    [InlineData("let g = Gauge(3); g.Alarm = F()", "value, alarm 70 at 3")]
    [InlineData("let g = Gauge(3); g.Alarm += F(); Print(g.Level)", "alarm of 3, value, alarm 73 at 3, 3")]
    [InlineData("Gauge(3).Alarm = F()", "value, alarm 70 at 3")]
    [InlineData("Print(Gauge(3).Alarm++)", "alarm of 3, alarm 4 at 3, 3")]
    public Task CustomAccessors_RunOnceForEachUse(string statements, string trace) => AssertGaugeTraceAsync(statements, trace);

    [Fact]
    public Task CustomAccessors_RunInTheBodyToo_OnEveryValueOfTheStruct() => AssertRunsAsync("""
        struct Limited(var Max: Int) {
            var Value: Int = 1
                get() { Print("get"); return field }
                mutating set(value) { if value > Max { Value = Max } else { Print("store $value"); field = value } }
            mutating func Fill(other: Limited) { Value = 99; self.Value += other.Value }
            init { Value += 4 }
        }
        func Main() {
            var l = Limited(10)
            Print(l)
            l.Fill(Limited(3))
        }
        """, "get\nstore 5\nget\nLimited(Max=10, Value=5)\nget\nstore 3\nstore 10\nget\nget\nstore 10\n");

    [Fact]
    public Task FieldOfAStruct_ChangesInPlace_InAMutatingSetter() => AssertRunsAsync("""
        struct Inner(var N: Int) { mutating func Up(): Int { N += 1; return N } }
        struct S {
            var Plain: Inner = Inner(1)
            var Held: Inner = Inner(5)
                mutating set(value) { field.N += value.N; Print(field.Up()) }
            mutating func Change() { Plain.N = 7; Plain.Up(); Held.N = 100 }
        }
        func Main() {
            var s = S()
            s.Held = Inner(10)
            s.Change()
            s.Plain.Up()
            Print(s)
        }
        """, "16\n117\nS(Plain=Inner(N=9), Held=Inner(N=117))\n");

    [Fact]
    public Task PrivateSetter_AndPrivateProperties_AreUsedInTheBody() => AssertRunsAsync("""
        struct Account(private let Rate: Int) {
            var Balance: Int = 0
                private set
            private var Changes: Int = 0
            mutating func Pay(n: Int) { Balance += n * Rate; Changes++ }
            func Doubled(): Account = Copy(Rate * 2)
        }
        func Main() {
            var a = Account(2)
            a.Pay(5)
            var b = a.Doubled()
            b.Pay(1)
            Print("${a.Balance} $b")
        }
        """, "10 Account(Rate=4, Balance=14, Changes=2)\n");

    // ---- Write-back ----

    /// <summary>
    /// The setter that does not change the gauge needs no setter of the property that holds it (rule 4.4).
    /// </summary>
    [Theory]
    [InlineData("box.Item.Percent = F()", "value, get item, set 70, set item 7")]
    [InlineData("box.Item.Percent += F()", "get item, get 3, value, set 100, set item 10")]
    [InlineData("box.Item.Alarm = F()", "get item, value, alarm 70 at 3")]
    [InlineData("box.Item.Alarm++", "get item, alarm of 3, alarm 4 at 3")]
    [InlineData("box.Fixed.Alarm = F()", "value, alarm 70 at 1")]
    [InlineData("box.Computed.Alarm += 1", "alarm of 2, alarm 3 at 2")]
    public Task SetterOfAStructInAProperty_StoresACopyBack_OnlyIfItIsMutating(string statement, string trace) => AssertGaugeTraceAsync($"let box = Box()\n{statement}", trace, """
        class Box {
            var Item: Gauge = Gauge(3)
                get() { Print("get item"); return field }
                set(value) { Print("set item ${value.Level}"); field = value }
            let Fixed: Gauge = Gauge(1)
            var Computed: Gauge
                get() = Gauge(2)
        }
        """);

    [Theory]
    [InlineData("Item.Percent += F()", "get item, get 3, value, set 100, set item 10")]
    [InlineData("Item.Alarm = F()", "get item, value, alarm 70 at 3")]
    [InlineData("Fixed.Alarm += 1", "alarm of 1, alarm 2 at 1")]
    public Task SetterOfAStructAtTheTopLevel_StoresACopyBack_OnlyIfItIsMutating(string statement, string trace) => AssertGaugeTraceAsync(statement, trace, """
        var Item: Gauge = Gauge(3)
            get() { Print("get item"); return field }
            set(value) { Print("set item ${value.Level}"); field = value }
        let Fixed = Gauge(1)
        """);

    [Fact]
    public Task CustomAccessorsOfAStruct_StoreCopiesBack_UntilASetterThatDoesNotChangeIt() => AssertRunsAsync("""
        class Shared(var Value: Point)
        struct Point(var X: Int, var Y: Int) { mutating func Up() { X++ } }
        struct View(let Source: Shared, var Own: Point) {
            var There: Point
                get() { Print("get there"); return Source.Value }
                set(value) { Print("set there"); Source.Value = value }
            var Here: Point
                get() { Print("get here"); return Own }
                mutating set(value) { Print("set here"); Own = value }
            mutating func Change() { There.X = 1; self.Here.Up() }
        }
        class Holder(var View: View) { }
        func Main() {
            let view = View(Shared(Point(5, 6)), Point(7, 8))
            view.There.X = 10
            view.There.Up()
            var other = view
            other.Here.Y += 1
            other.Change()
            let holder = Holder(other)
            holder.View.Here.X = 20
            holder.View.There.Y = 30
            Print("${view.Source.Value} ${view.Own} ${other.Own} ${holder.View.Own}")
        }
        """, """
        get there
        set there
        get there
        set there
        get here
        set here
        get there
        set there
        get here
        set here
        get here
        set here
        get there
        set there
        Point(X=1, Y=30) Point(X=7, Y=8) Point(X=8, Y=9) Point(X=20, Y=9)

        """);

    // ---- Construction ----

    [Fact]
    public Task InitializersAndBlocks_RunTogetherInSourceOrder() => AssertRunsAsync("""
        struct A(let Start: Int = Trace(0), step: Int = 2) {
            let First: Int = Trace(Start + 1)
            init { Trace(step); Second = 0; Second += 10 }
            var Second: Int
            let Third = Trace(3)
        }
        func Trace(n: Int): Int { Print(n); return n }
        func Main() { Print(A()); Print(A(5, 6)) }
        """, "0\n1\n2\n3\nA(Start=0, First=1, Second=10, Third=3)\n6\n6\n3\nA(Start=5, First=6, Second=10, Third=3)\n");

    [Fact]
    public Task Constructors_InitializeTheStruct_OrDelegate() => AssertRunsAsync("""
        struct Span {
            let From: Int
            let To: Int
            var Made: String = Trace("initializer")
            init(from: Int, to: Int) {
                From = from
                self.To = to
                if to < from { return }
                Made += " in order"
            }
            init(to: Int = 5) { self.init(0, to: to); Made = "short"; Print(Size()) }
            init(text: String, up: Bool, by: Int = up ? 1 : -1) {
                self.init(from: Int.Parse(text), to: Int.Parse(text) + by)
            }
            func Size(): Int = To - From
        }
        func Trace(s: String): String { Print(s); return "made" }
        func Main() {
            Print(Span(1, 3))
            Print(Span())
            Print(Span("7", false))
            Print(Span(up: true, by: 4, text: "1"))
        }
        """, """
        initializer
        Span(From=1, To=3, Made=made in order)
        initializer
        5
        Span(From=0, To=5, Made=short)
        initializer
        Span(From=7, To=6, Made=made)
        initializer
        Span(From=1, To=5, Made=made in order)

        """);

    [Fact]
    public Task StructWithoutAConstructor_RunsItsInitializers_WhenItIsCreatedWithoutArguments() => AssertRunsAsync("""
        struct A {
            var X: Int = 3
            init { X *= 2 }
        }
        func F(a: A = A()): Int = a.X
        func Main() { Print(A()); Print(F()) }
        """, "A(X=6)\n6\n");

    [Fact]
    public Task DelegatedArguments_MayBranch() => AssertRunsAsync("""
        struct S(let A: Int, let B: Int = 9, let C: String = "c") {
            var D: Int = A + B
            init(flag: Bool) { self.init(flag ? 1 : 2, C: if flag { "yes" } else { "no" }) }
            init(n: String) { self.init(when n { "one" -> 1; else -> 0 }, n == "two" || n == "one" ? 3 : 4); D++ }
        }
        func Main() { Print("${S(true)} ${S(false)} ${S("one")} ${S("x")}") }
        """, "S(A=1, B=9, C=yes, D=10) S(A=2, B=9, C=no, D=11) S(A=1, B=3, C=c, D=5) S(A=0, B=4, C=c, D=5)\n");

    [Fact]
    public async Task ExceptionInAConstructor_ReachesTheCaller()
    {
        var result = await RunAsync("""
            struct S(text: String) {
                let A: Int = Int.Parse(text)
                init { Print("not reached") }
            }
            func Main() { S("x") }
            """);

        Assert.IsType<FormatException>(result.Exception);
        Assert.Equal("", result.Output);
    }

    [Fact]
    public void AssigningSelf_InAConstructorThatDoesNotDelegate_IsAnError() => AssertDiagnostics("""
        struct S {
            var X: Int
            init(x: Int) { X = x; self = S(1) }
        }
        func Main() { }
        """, "SILK2166 3:27: Cannot assign to 'self' during construction; assign its properties instead");

    // ---- Generated members ----

    [Fact]
    public Task GeneratedMembers_UseTheStoredProperties() => AssertRunsAsync("""
        struct S(let X: Int) {
            var Y: Int = 1
            var Z: Int
                get() = X * 100
        }
        struct D {
            var C: Int = 1
                get() = field * 2
        }
        func Main() {
            Print(S(2))
            var s = S(2)
            Print("${s == S(2)} ${s.GetHashCode() == S(2).GetHashCode()}")
            s.Y = 5
            Print("${s == S(2)} ${s.Equals(S(2))} ${s.Copy()} ${s.Copy(X: 3)} ${s.Copy(3).Y}")

            var d = D()
            d.C = 3
            Print("$d ${d == D()} ${D() == D()} ${d.Copy() == d}")
            var e = D()
            e.C = 3
            Print("${d == e} ${d.GetHashCode() == e.GetHashCode()}")
        }
        """, "S(X=2, Y=1)\ntrue true\nfalse false S(X=2, Y=5) S(X=3, Y=5) 5\nD(C=6) false true true\ntrue true\n");

    [Fact]
    public Task Copy_RunsNoConstructorAndNoSetter() => AssertRunsAsync("""
        struct S(var X: Int) {
            init { Print("init") }
            var Y: Int = 1
                mutating set(value) { Print("set"); field = value }
        }
        func Main() {
            var s = S(1)
            s.Y = 2
            Print(s.Copy(X: 5))
        }
        """, "init\nset\nS(X=5, Y=2)\n");

    [Fact]
    public void DotNet_SeesTheConstructorsAndAccessors() => WithLoadedProgram("""
        public struct S {
            let A: Int
            var B: Int = 1
                private set
            init() { A = 5 }
            private init(a: Int) { A = a }
        }
        func Main() { }
        """, static program =>
    {
        var type = program.Assembly.GetType("S", throwOnError: true)!;

        Assert.Equal(
            [("", true), ("a", false)],
            type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Select(static constructor => (string.Join(", ", constructor.GetParameters().Select(static parameter => parameter.Name)), constructor.IsPublic)));
        var value = Activator.CreateInstance(type);
        Assert.Equal((5, 1), (type.GetProperty("A")!.GetValue(value), type.GetProperty("B")!.GetValue(value)));
        Assert.True(type.GetProperty("B")!.SetMethod!.IsPrivate);
        Assert.Equal("S(A=0, B=0)", Activator.CreateInstance(type.MakeArrayType(), 1) is Array array ? array.GetValue(0)!.ToString() : null);
    });
}
