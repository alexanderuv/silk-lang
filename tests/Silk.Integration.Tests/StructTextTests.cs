using System.Globalization;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The text of a struct that the program declares: its name and properties (rule 3.12.2), or what
/// its own <c>ToString</c> returns, which like its own <c>GetHashCode</c> is used everywhere (rule 4.4.6).
/// One that implements <c>IFormattable</c> has its default format instead.
/// </summary>
public sealed class StructTextTests
{
    private const string Point = "struct Point(let X: Int, let Y: Int)";

    [Fact]
    public async Task EveryWayToText_GivesTheNameAndTheProperties_InAnyCulture()
    {
        var result = await RunAsync($$"""
            namespace A.B
            {{Point}}
            struct S(let A: Double, let B: Bool, let C: String, let D: Char, let P: Point)
            func Main() {
                let s = S(1.5, true, "a b", 'x', Point(1, 2))
                Print(s.ToString())
                Print(s)
                Print("$s")
                Print("" + s)
                var text = "<"
                text += s
                Print(text)
                let a: Any = s
                Print(a)
                Print(a.ToString())
            }
            """, CultureInfo.GetCultureInfo("de-DE"));

        const string Text = "S(A=1.5, B=true, C=a b, D=x, P=Point(X=1, Y=2))";
        Assert.Null(result.Exception);
        Assert.Equal($"{Text}\n{Text}\n{Text}\n{Text}\n<{Text}\n{Text}\n{Text}\n", result.Output);
    }

    [Theory]
    [InlineData("Any", "true", "true")]
    [InlineData("Any", "1.5", "1.5")]
    [InlineData("Any", "Point(1, 2)", "Point(X=1, Y=2)")]
    [InlineData("Any", "Nulls.Object()", "null")]
    [InlineData("String", "Nulls.Text()", "null")]
    [InlineData("String", "\"a, \\\"b\\\"\"", "a, \"b\"")]
    [InlineData("NInt", "NInt(5)", "5")]
    [InlineData("UInt64", "7", "7")]
    [InlineData("Float", "0.25f", "0.25")]
    [InlineData("DayOfWeek", "DayOfWeek.Monday", "Monday")]
    [InlineData("DateTime", "DateTime(2024, 1, 15)", "01/15/2024 00:00:00")]
    [InlineData("Version", "Version(1, 2)", "1.2")]
    [InlineData("Silent", "Silent()", "")]
    public async Task Property_HasItsOwnTextForm(string type, string value, string text)
    {
        var result = await RunAsync($$"""
            {{Point}}
            struct S(let V: {{type}}, let N: Int)
            func Main() { Print(S({{value}}, 1)) }
            """, CultureInfo.GetCultureInfo("de-DE"), options: WithLibrary);

        Assert.Null(result.Exception);
        Assert.Equal($"S(V={text}, N=1)\n", result.Output);
    }

    [Theory]
    [InlineData("struct Empty")]
    [InlineData("struct Empty()")]
    [InlineData("struct Empty { }")]
    [InlineData("struct Empty(unused: Int = 1)")]
    public Task StructWithoutProperties_HasEmptyParentheses(string declaration) => AssertRunsAsync($$"""
        {{declaration}}
        func Main() {
            Print(Empty())
            Print("${Empty() == Empty()} ${Empty().GetHashCode() == Empty().GetHashCode()} ${Empty().Copy()}")
        }
        """, "Empty()\ntrue true Empty()\n");

    [Fact]
    public Task EscapedName_IsWrittenWithoutBackticks() => AssertRunsAsync("""
        struct Token(let `class`: Int)
        func Main() { Print(Token(1)) }
        """, "Token(class=1)\n");

    [Fact]
    public Task Text_IsTakenFromEveryKindOfValue() => AssertRunsAsync($$"""
        {{Point}}
        struct Line(let Start: Point)
        func Make(): Point { Print("made"); return Point(3, 4) }
        func Show(p: Point) { Print(p) }
        func Main() {
            let one = Point(1, 2)
            Show(one)
            Print(Make())
            Print(Line(one).Start)
            Print("${Make()} $one")
            for i in 1...3 { Print(i == 1 ? one : i == 2 ? "text" : true) }
            Print(when one.X { 1 -> one; else -> Point(0, 0) })
            let v: ValueType = one
            Print(v)
        }
        """, """
        Point(X=1, Y=2)
        made
        Point(X=3, Y=4)
        Point(X=1, Y=2)
        made
        Point(X=3, Y=4) Point(X=1, Y=2)
        Point(X=1, Y=2)
        text
        true
        Point(X=1, Y=2)
        Point(X=1, Y=2)

        """);

    [Fact]
    public Task Self_HasTheTextOfTheWholeStruct() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            func Text(): String = "${self}"
            func Called(): String = ToString() + self.ToString()
            func Next(): String {
                var copy = self
                copy.Count += 1
                return "$copy after ${self}"
            }
            mutating func Up() { Count += 1; Print(self) }
        }
        func Main() {
            var c = Counter(1)
            Print(c.Text())
            Print(c.Called())
            Print(c.Next())
            c.Up()
        }
        """, """
        Counter(Count=1)
        Counter(Count=1)Counter(Count=1)
        Counter(Count=2) after Counter(Count=1)
        Counter(Count=2)

        """);

    private const string Id = """
        struct Id(let Text: String, let Note: Int) {
            override func ToString(): String = "#" + Text
            override func GetHashCode(): Int { return 7 }
            func ToString(radix: Int): String = "${self} in $radix"
        }
        struct Holder(let Held: Id, let Any: Any)
        """;

    [Fact]
    public Task OverriddenToString_IsUsedEverywhere() => AssertRunsAsync($$"""
        {{Id}}
        func Main() {
            let id = Id("a", 1)
            Print(id)
            Print("$id ${id.ToString()} ${id.ToString(8)}")
            Print("" + id)
            let a: Any = id
            Print("$a ${a.ToString()}")
            Print(Holder(id, id))
        }
        """, "#a\n#a #a #a in 8\n#a\n#a #a\nHolder(Held=#a, Any=#a)\n");

    [Fact]
    public Task OverriddenGetHashCode_IsUsedByTheStructThatHoldsTheValue() => AssertRunsAsync($$"""
        {{Id}}
        struct Only(let Held: Id)
        func Main() {
            let a: Any = Id("a", 1)
            Print("${a.GetHashCode()} ${Id("b", 2).GetHashCode()}")
            Print("${Only(Id("a", 1)).GetHashCode() == Only(Id("b", 2)).GetHashCode()} ${Only(Id("a", 1)) == Only(Id("b", 2))}")
        }
        """, "7 7\ntrue false\n");

    [Fact]
    public Task Text_ShowsAChangeAtEveryDepth_OutsideTheStructAndInside() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            mutating func Increment() { Count += 1 }
        }
        struct Pair(var A: Counter, var B: Counter) {
            mutating func Change() { A.Count = 1; A.Increment(); B.Count += 3; B.Count++; Print(self); Print(B) }
        }
        struct Outer(var P: Pair, let Name: String)
        func Main() {
            var p = Pair(Counter(0), Counter(0))
            p.A.Count = 1
            p.A.Increment()
            p.B.Count += 3
            p.B.Count++
            Print(p)
            p = Pair(Counter(0), Counter(0))
            p.Change()
            var o = Outer(p, "o")
            o.P.A.Count = 7
            o.P.B.Increment()
            Print("$o ${o.P} ${o.P.B}")
            Print(p)
        }
        """, """
        Pair(A=Counter(Count=2), B=Counter(Count=4))
        Pair(A=Counter(Count=2), B=Counter(Count=4))
        Counter(Count=4)
        Outer(P=Pair(A=Counter(Count=7), B=Counter(Count=5)), Name=o) Pair(A=Counter(Count=7), B=Counter(Count=5)) Counter(Count=5)
        Pair(A=Counter(Count=2), B=Counter(Count=4))

        """);

    [Fact]
    public Task OverriddenMembers_SeeAChangeAtEveryDepth() => AssertRunsAsync("""
        struct Money(var Cents: Int) {
            override func ToString(): String = "${Cents}c"
            override func GetHashCode(): Int = Cents
        }
        struct Item(var Price: Money) {
            override func ToString(): String = "costs ${Price}, ${Price.ToString()}, ${Price.GetHashCode()}"
            mutating func Raise(): String { Price.Cents += 1; return "$Price" }
        }
        struct Order(var First: Item)
        func Main() {
            var o = Order(Item(Money(1)))
            let before: Any = o
            o.First.Price.Cents = 5
            Print("$o ${o.First.Price.GetHashCode()}")
            Print("${o.First.Price} ${o.First.Raise()} ${o.First.Price}")
            Print(before)
        }
        """, """
        Order(First=costs 5c, 5c, 5) 5
        5c 6c 6c
        Order(First=costs 1c, 1c, 1)

        """);

    [Fact]
    public Task Override_MayInferItsReturnType_AndReturnNull() => AssertRunsAsync("""
        struct Quiet(let N: Int) {
            override func ToString() = Nulls.Text()
            override func GetHashCode() = Twice()
            func Twice() = N * 2
        }
        struct Holder(let Held: Quiet)
        func Main() {
            Print(Quiet(1))
            Print("<${Quiet(1)}> ${Holder(Quiet(1))} ${Quiet(4).GetHashCode()}")
        }
        """, "\n<> Holder(Held=) 8\n", WithLibrary);

    [Fact]
    public Task GetType_IsTheTypeOfTheStruct() => AssertRunsAsync($$"""
        namespace A.B
        struct Point(let X: Int) {
            func Name(): String = GetType().Name + self.GetType().Name
        }
        func Main() {
            Print(Point(1).GetType())
            Print(Point(1).Name())
        }
        """, "A.B.Point\nPointPoint\n");

    /// <summary>
    /// A struct with <c>IFormattable</c> has one text, however it is held. Only a call of <c>ToString</c> gives the other.
    /// </summary>
    [Theory]
    [InlineData("struct S(let X: Int) : IFormatsItself", "S(X=1)")]
    [InlineData("struct S(var X: Int) : IFormatsItself", "S(X=1)")]
    [InlineData("struct S(let X: Int) : IFormatsItself { override func ToString(): String = \"own\" }", "own")]
    [InlineData("interface IShown : IFormatsItself\nstruct S(let X: Int) : IShown", "S(X=1)")]
    public Task FormattableStruct_HasTheFormattedTextEverywhere(string declaration, string ownText) => AssertRunsAsync($$"""
        {{declaration}}
        struct Pair(let A: S, let B: Any)
        class Box(var Held: S)
        func Make(): S {
            Print("made")
            return S(1)
        }
        func ShowInterface(x: IFormatsItself) { Print("$x") }
        func Main() {
            let s = S(1)
            let any: Any = s
            let c = s.X == 1
            Print(s)
            Print(any)
            Print("$s $any")
            var sum = "" + s
            sum += s
            Print(sum)
            ShowInterface(s)
            Print(Pair(s, s))
            Print(Make())
            Print(Box(s).Held)
            Print(c ? s : "x")
            Print(when { !c -> 1; else -> { let held = s; held } })
            let branch: Any = if c { s } else { 2 }
            Print(branch)
            Print("${s.ToString()} ${any.ToString()}")
        }
        """, "F\nF\nF F\nFF\nF\nPair(A=F, B=F)\nmade\nF\nF\nF\nF\nF\n".Replace("F", "formatted none ''", StringComparison.Ordinal)
             + $"{ownText} {ownText}\n", WithLibrary);

    [Fact]
    public Task FormattableStruct_IsNotChangedByItsText() => AssertRunsAsync("""
        struct Counter(var N: Int) : ICountsTexts {
            override mutating func Next(): Int { N += 1; return N }
            func Text(): String = "${self} ${self}"
            mutating func TextWhenMutating(): String = "${self} ${self}"
        }
        struct Pair(var A: Counter, let B: Counter)
        func Main() {
            var c = Counter(1)
            let any: Any = c
            Print("$c$c $any " + c + c.Text() + c.TextWhenMutating() + c.N)
            let pair = Pair(c, c)
            Print("$pair $pair ${pair.A} ${pair.B.N}")
        }
        """, "text 2text 2 text 2 text 2text 2 text 2text 2 text 21\n"
             + "Pair(A=text 2, B=text 2) Pair(A=text 2, B=text 2) text 2 1\n", WithLibrary);

    [Fact]
    public Task FormattableStruct_WithoutAText_IsTheEmptyString() => AssertRunsAsync("""
        struct S : IFormatsNothing
        func Main() {
            let any: Any = S()
            Print("<${S()}$any>")
        }
        """, "<>\n", WithLibrary);

    [Fact]
    public void DotNet_SeesTheText() => WithLoadedProgram($$"""
        {{Id}}
        {{Point}}
        struct Named(let Name: String, let At: Point) {
            func Same(): Bool = self == self && Equals(self)
            func PrintName() { Print(Name) }
            func Length(): Int = Name.Length
        }
        func Main() { }
        """, static program =>
    {
        var id = Create("Id", "a", 1);
        Assert.Equal("#a", id.ToString());
        Assert.Equal("#a", $"{id}");
        Assert.Equal(7, id.GetHashCode());
        Assert.Equal("Point(X=1, Y=2)", Create("Point", 1, 2).ToString());

        // The zero value, whose String is null (rule 4.4.12).
        var zero = Create("Named");
        Assert.Equal("Named(Name=null, At=Point(X=0, Y=0))", zero.ToString());
        Assert.Equal(true, Call(zero, "Same"));
        using (var output = new StringWriter { NewLine = "\n" })
        {
            using (ConsoleCapture.RedirectTo(output))
                Call(zero, "PrintName");
            Assert.Equal("null\n", output.ToString());
        }

        var copy = Call(zero, "Copy", null, Create("Point", 1, 2))!;
        Assert.Equal("Named(Name=null, At=Point(X=1, Y=2))", copy.ToString());
        Assert.False(copy.Equals(zero));
        Assert.IsType<NullReferenceException>(
            Assert.Throws<System.Reflection.TargetInvocationException>(() => Call(zero, "Length")).InnerException);

        object Create(string type, params object[] arguments)
            => Activator.CreateInstance(program.Assembly.GetType(type, throwOnError: true)!, arguments)!;
        static object? Call(object value, string method, params object?[] arguments) => value.GetType().GetMethod(method)!.Invoke(value, arguments);
    });
}
