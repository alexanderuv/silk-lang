using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>a!!</c> (rules 7.8 and 7.9): what it gives, and what it throws for null.
/// </summary>
public sealed class NotNullTests
{
    private const string Types = """
        interface Shape { func Area(): Int }
        struct Tile(var Side: Int) : Shape { override func Area(): Int = Side * Side }
        class Room(let Size: Int) : Shape {
            var Name: String? = null
            override func Area(): Int = Size
        }
        """;

    /// <summary>
    /// Every kind of type throws the same exception, which is never the one of <c>Nullable.Value</c>.
    /// </summary>
    [Theory]
    [InlineData("String?", "value!!")]
    [InlineData("String?", "value!!.Length")]
    [InlineData("Any?", "value!!")]
    [InlineData("Room?", "value!!.Area()")]
    [InlineData("Shape?", "value!!")]
    [InlineData("Shape?", "value!!.Area()")]
    [InlineData("Version?", "value!!")]
    [InlineData("Int?", "value!!")]
    [InlineData("Int?", "1 + value!!")]
    [InlineData("Bool?", "!value!!")]
    [InlineData("Double?", "value!!.ToString()")]
    [InlineData("Tile?", "value!!")]
    [InlineData("Tile?", "value!!.Side")]
    [InlineData("DayOfWeek?", "value!!")]
    [InlineData("Guid?", "value!!")]
    public async Task Null_ThrowsTheSameExceptionForEveryType(string type, string expression)
    {
        var result = await RunAsync($$"""
            {{Types}}
            func Find(): {{type}} {
                Print("once")
                return null
            }
            func Main() {
                let value = Find()
                Print("before")
                Print({{expression}})
                Print("after")
            }
            """);

        Assert.Equal("once\nbefore\n", result.Output);
        var exception = Assert.IsType<NullReferenceException>(result.Exception);
        Assert.Equal("A value expected to be non-null was null.", exception.Message);
    }

    [Fact]
    public async Task Statement_ThrowsForNull()
    {
        var result = await RunAsync("""
            func Find(n: Int): Int? {
                Print(n)
                return n > 0 ? n : null
            }
            func Main() {
                Find(1)!!
                Find(0)!!
                Print("after")
            }
            """);

        Assert.Equal("1\n0\n", result.Output);
        Assert.IsType<NullReferenceException>(result.Exception);
    }

    /// <summary>
    /// The IL drops what is on the stack before a jump, and never branches while an address is on it.
    /// </summary>
    [Fact]
    public Task ChangesAndCalls_WorkWithAValueThatLeavesOrThrows() => AssertRunsAsync("""
        struct P(var X: Int) { mutating func Add(n: Int): Int { X += n; return X } }
        struct S(var Count: Int?, var Name: String?) {
            func Get(): Int = Count!! + Name!!.Length
            mutating func Set(n: Int?): Int { Count = n ?? return -1; return Count!! }
        }
        class Holder(var Item: P)

        func Over(n: Int): String = "Int"
        func Over(s: String): String = "String"
        func Three(a: Int, b: Int, c: Int): String = "$a$b$c"

        func Change(h: Holder, n: Int?): Int {
            h.Item.X = n ?? return -1
            h.Item.X += n ?? return -2
            return h.Item.Add(n ?? return -3)
        }
        func ChangeLocal(n: Int?, m: Int?): Int {
            var p = P(1)
            p.X += n!!
            let first = p.Add(m ?? return p.X)
            return first * 100 + p.Add(1 + n!!)
        }
        func Chosen(n: Int?, s: String?): String { return Over(n ?? return "none") + Over(s ?? return "nos") }
        func Named(n: Int?): String { return Three(c: n ?? return "x", a: n!!, b: 3) }
        func Text(s: String?, n: Int?): String { return "a" + s!! + "${n!!} ${s ?? return "early"}" + (n ?? return "late") }
        func Parse(s: String?, n: Int?): Int {
            var result = 0
            Int.TryParse(s ?? return -1, &result)
            return result + n!!
        }

        func Main() {
            let h = Holder(P(1))
            Print("${Change(h, 3)} ${Change(h, null)} ${h.Item.X}")
            Print("${ChangeLocal(2, 5)} ${ChangeLocal(2, null)}")
            Print("${Chosen(1, "a")} ${Chosen(null, "a")} ${Chosen(1, null)}")
            Print("${Named(1)} ${Named(null)} ${Text("b", 1)} ${Parse("4", 2)} ${Parse(null, 2)}")
            var s = S(1, "ab")
            Print("${s.Get()} ${s.Set(5)} ${s.Set(null)} ${s.Count!!}")
        }
        """,
        """
        9 -1 9
        811 3
        IntString none nos
        131 x ab1 b1 6 -1
        3 5 -1 5

        """);

    /// <summary>
    /// The result of <c>as?</c> may be null, both for null and for another type (rule 7.11).
    /// </summary>
    [Fact]
    public Task SafeCasts_CanBeAssertedAndLeft() => AssertRunsAsync("""
        struct Point(let X: Int)
        func Number(v: Any?): Int = v as? Int ?? return -1
        func Text(v: Any?): String {
            let text = v as? String ?? return "no text"
            return text.ToUpper()
        }
        func X(v: Any?): Int { return (v as? Point ?? return -2).X }
        func Sum(v: Any?): Int = (v as? Int)!! + 1
        func Read(v: Any?): Int = (v as? Point)!!.X

        func Main() {
            Print("${Number(5)} ${Number("a")} ${Number(null)}")
            Print("${Text("a")} ${Text(5)} ${Text(null)}")
            Print("${X(Point(3))} ${X(5)} ${X(null)}")
            Print("${Sum(5)} ${Read(Point(4))}")
        }
        """,
        """
        5 -1 -1
        A no text no text
        3 -2 -2
        6 4

        """);

    [Theory]
    [InlineData("(v as? Int)!!", "null")]
    [InlineData("(v as? Int)!!", "\"a\"")]
    [InlineData("(v as? Point)!!.X", "null")]
    [InlineData("(v as? Point)!!.X", "5")]
    [InlineData("(v as? String)!!", "5")]
    public async Task FailedSafeCast_ThrowsWhenAsserted(string expression, string value)
    {
        var result = await RunAsync($$"""
            struct Point(let X: Int)
            func Main() {
                let v: Any? = {{value}}
                Print({{expression}})
            }
            """);

        Assert.Equal("A value expected to be non-null was null.", Assert.IsType<NullReferenceException>(result.Exception).Message);
    }

    [Fact]
    public Task DotNetValues_WorkLikeThoseOfSilk() => AssertRunsAsync("""
        func Main() {
            let person: Person? = Person()
            let id: Guid? = Guid.Empty
            let day: DayOfWeek? = .Monday
            Print("${person!!.Age} ${id!!.ToString("N").Length} ${day!!} ${id!! == Guid.Empty}")
        }
        """,
        """
        36 32 Monday true

        """, WithLibrary);
}
