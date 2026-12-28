using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// A comparison with a value whose type has no <c>?</c> proves that the other one is not null where they are equal (rule 7.12.1).
/// </summary>
public sealed class ComparisonNullTestTests
{
    /// <summary>
    /// Conditions, early returns, loops and the entries of a <c>when</c>, each with null and with values.
    /// </summary>
    [Fact]
    public Task Comparison_NarrowsWhereItIsTrue() => AssertRunsAsync("""
        class Node(let Name: String?, let Next: Node?)
        func Same(op: String?): Int { if op == "+" { return op.Length }; return -1 }
        func Exit(op: String?): Int { if op != "+" && "--" != op { return -1 }; return op.Length }
        func Entry(s: String?): Int = when s { "a", "bc" -> s.Length; null -> -1; else -> 0 }
        func Subject(name: String, s: String?): Int = when name { s -> s.Length; else -> -1 }
        func Chosen(s: String?): Int = when { s == "a", s == "bc" -> s.Length; else -> -1 }
        func Wide(n: Int?, long: Long): Int = n == long ? n + 1 : -1
        func Code(c: Char?): Int { if c == 'a' { let d: Char = c; return d == 97 ? 1 : 2 }; return -1 }
        func Boxed(v: Any?): String = v == 5 || v == "x" ? v.ToString() : "-"
        func Known(a: String?, b: String?): Int { if b == null { return -2 }; return a == b ? a.Length + b.Length : -1 }
        func Linked(node: Node, next: Node): String = node.Next === next && next.Name == "b" ? "${node.Next.Name} ${next.Name.Length}" : "-"
        func Loop(s: String?): Int { var n = 0; while s == "abc" && n < s.Length { n += 1 }; return n }
        func Main() {
            Print("${Same("+")} ${Same("-")} ${Same(null)}")
            Print("${Exit("+")} ${Exit("--")} ${Exit("")} ${Exit(null)}")
            Print("${Entry("a")} ${Entry("bc")} ${Entry("")} ${Entry(null)}")
            Print("${Subject("abc", "abc")} ${Subject("abc", "")} ${Subject("abc", null)}")
            Print("${Chosen("bc")} ${Chosen("")} ${Chosen(null)}")
            Print("${Wide(0, 0L)} ${Wide(1, 2L)} ${Wide(null, 0L)}")
            Print("${Code('a')} ${Code('b')} ${Code(null)}")
            Print("${Boxed(5)} ${Boxed("x")} ${Boxed(6)} ${Boxed(null)}")
            Print("${Known("ab", "ab")} ${Known(null, "ab")} ${Known(null, null)}")
            let last = Node("b", null)
            Print("${Linked(Node("a", last), last)} ${Linked(Node("a", null), last)} ${Linked(Node("a", last), Node(null, null))}")
            Print("${Loop("abc")} ${Loop("ab")} ${Loop(null)}")
        }
        """, """
        1 -1 -1
        1 2 -1 -1
        1 2 0 -1
        3 -1 -1
        2 -1 -1
        1 -1 -1
        1 -1 -1
        5 x - -
        4 -1 -2
        b 1 - -
        3 0 0

        """);

    /// <summary>
    /// Null equals only null, also where an <c>Equals</c> returns <c>true</c> for everything: it is not called for null (rule 5.5.4).
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public Task EqualsThatTakesNull_LetsNoNullThrough(string kind) => AssertRunsAsync($$"""
        interface Named { func Name(): String }
        {{kind}} Item(let Id: Int) : Named, System.IComparable {
            override func Equals(other: Any?): Bool = true
            override func GetHashCode(): Int = 0
            override func CompareTo(other: Any?): Int = 0
            override func Name(): String = "item $Id"
        }
        func Own(x: Item?, y: Item): String { if x == y { return x.Name() }; return "-" }
        func Turned(x: Item?, y: Item): String { if y != x { return "-" }; return x.Name() }
        func Face(x: Named?, y: Item): String = x == y ? x.Name() : "-"
        func Item(x: Item?, y: Named): String = y == x ? x.Name() : "-"
        func DotNet(x: System.IComparable?, y: Item): String = x == y ? x.ToString() : "-"
        func Object(x: Any?, y: Item): Bool = y == x ? x.Equals(y) : false
        func Entry(x: Item?, y: Item): String = when x { y -> x.Name(); else -> "-" }
        func Turn(x: Item?, y: Item): String = when y { x -> x.Name(); else -> "-" }
        func Main() {
            let y = Item(2)
            for x in 0...1 {
                let value: Item? = x == 0 ? null : Item(1)
                Print("${Own(value, y)}, ${Turned(value, y)}, ${Face(value, y)}, ${Item(value, y)}, ${DotNet(value, y).Length > 1}, ${Object(value, y)}, ${Entry(value, y)}, ${Turn(value, y)}")
            }
        }
        """, """
        -, -, -, -, false, false, -, -
        item 1, item 1, item 1, item 1, true, true, item 1, item 1

        """);

    /// <summary>
    /// <c>NaN</c> equals nothing, and a value of a .NET type is compared by its <c>Equals</c>.
    /// </summary>
    [Fact]
    public Task DotNetValuesAndNaN_LetNoNullThrough() => AssertRunsAsync("""
        import System.DayOfWeek
        func Number(d: Double?, e: Double): Double { if d != e { return -1.0 }; return d + 1.0 }
        func Day(day: DayOfWeek?): String = when day { .Monday -> day.ToString(); else -> "-" }
        func Id(id: System.Guid?): String = id == System.Guid.Empty ? id.ToString().Substring(0, 4) : "-"
        func Version(v: System.Version?, w: System.Version): Int = w == v ? v.Major : -1
        func Main() {
            let nan = 0.0 / 0.0
            Print("${Number(1.5, 1.5)} ${Number(nan, nan)} ${Number(null, nan)} ${Number(null, 0.0)}")
            Print("${Day(.Monday)} ${Day(.Sunday)} ${Day(null)}")
            Print("${Id(System.Guid())} ${Id(null)}")
            Print("${Version(System.Version(3, 1), System.Version(3, 1))} ${Version(null, System.Version(3, 1))}")
        }
        """, """
        2.5 -1 -1 -1
        Monday - -
        0000 -
        3 -1

        """);
}
