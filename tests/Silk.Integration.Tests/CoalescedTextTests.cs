using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// A <c>??</c> between a string and a value of another type, which becomes text (rule 7.6.1).
/// </summary>
public sealed class CoalescedTextTests
{
    [Fact]
    public Task OtherOperand_BecomesText() => AssertRunsAsync("""
        func Describe(age: Int?, name: String?) {
            Print("Age: ${age ?? "unknown"}, name: ${name ?? 5}")
            let label = age ?? "unknown"
            let other = name ?? 5
            Print("${label.Length} ${other.Length}")

            // Null stays null.
            let first = age ?? name
            let second = name ?? age
            Print("${first == null} ${second == null} ${first?.Length} ${second?.ToUpper()}")
        }

        func Main() {
            Describe(30, "Ann")
            Describe(null, "Ann")
            Describe(30, null)
            Describe(null, null)
        }
        """,
        """
        Age: 30, name: Ann
        2 3
        false false 2 ANN
        Age: unknown, name: Ann
        7 3
        false false 3 ANN
        Age: 30, name: 5
        2 1
        false false 2 30
        Age: unknown, name: 5
        7 1
        true true null null

        """);

    [Fact]
    public Task Operands_RunOnce_AndOnlyWhenTheyAreNeeded() => AssertRunsAsync("""
        class Named(let Name: String) { override func ToString(): String { Print("text of $Name"); return Name } }
        func Number(n: Int?): Int? { Print("number"); return n }
        func Text(s: String?): String? { Print("text"); return s }
        func Object(name: String?): Named? { Print("object"); return name == null ? null : Named(name) }

        func Main() {
            Print(Number(1) ?? Text("a") ?? "x")
            Print((Number(null) ?? Text("b") ?? "x").Length)
            let c = Number(null) ?? Text(null) ?? "x"
            Print(c)
            let d = Text(null) ?? Object("d")
            Print(d)
            let e = Text("e") ?? Object("not used")
            Print(e)
            let f = Text(null) ?? Object(null)
            Print(f)
            let g = Object("g") ?? Text("not used") ?? Number(2)
            Print(g)
            let h = (Object(null) ?? Text(null)) ?? Number(3)
            Print(h)
        }
        """,
        """
        number
        1
        number
        text
        1
        number
        text
        x
        text
        object
        text of d
        d
        text
        e
        text
        object
        null
        object
        text of g
        g
        object
        text
        number
        3

        """);

    [Fact]
    public Task Result_WorksWhereverAStringDoes() => AssertRunsAsync("""
        let top = Pick(0) ?? "top"
        let typed: String = Pick(1) ?? "top"
        class Card(let Age: Int?) {
            let Label: String = Age ?? "none"
            let Other = Age ?? "none"
            var Late: String
            init { Late = Age ?? "late" }
        }
        func Pick(n: Int): Int? = n > 0 ? n : null
        func Label(age: Int?): String = age ?? "none"
        func Maybe(age: Int?, name: String?): String? = age ?? name
        func Inferred(age: Int?) = age ?? "none"
        func WithDefault(age: Int?, text: String = age ?? "default"): String = text
        func Early(age: Int?, name: String?): String {
            let text = age ?? (if name == null { return "early" } else { name })
            return "<$text>"
        }
        func Never(age: Int?): String {
            for i in 1...2 {
                let text = i.ToString() + (age ?? (if i == 1 { continue } else { "x" }))
                return text
            }
            return "never"
        }

        func Main() {
            Print("$top $typed ${Card(null).Label} ${Card(4).Other} ${Card(null).Late}")
            Print("${Label(null)} ${Label(1)} ${Maybe(null, null) == null} ${Inferred(2)} ${WithDefault(null)} ${WithDefault(3)}")
            Print("${Early(null, null)} ${Early(null, "n")} ${Early(5, null)} ${Never(null)} ${Never(7)}")
            let n = Pick(0)
            let seven = Pick(7)
            Print((n ?? "abc").Substring(1) + (seven ?? "x") + 1)
            Print(when seven ?? "x" { "7" -> "seven"; else -> "other" })
            Print("${(n ?? "x") == "x"} ${n ?? "x" == "x"} ${"abc".IndexOf(n ?? "c")}")
            var sum = "sum "
            sum += seven ?? "x"
            sum = n ?? sum
            Print(sum)
            let branch = seven == 7 ? (seven ?? "x") : "y"
            let held: Any = seven == 7 ? (seven ?? "x") : 5
            let asString: String = n ?? (seven == 7 ? "yes" : "no")
            let ofBranches: String = (seven == 7 ? null : 1) ?? "null"
            let numbers: String = (null as String?) ?? (seven == 7 ? 1 : 2.5)
            let nested = seven == 7 ? (n ?? "text") : n as Any?
            Print("$branch $held $asString $ofBranches $numbers ${nested is String}")

            // Another expected type takes the operands as they are.
            let any: Any = seven ?? "x"
            Print(any.GetType())
            Print(seven ?? "x")
        }
        """,
        """
        top 1 none 4 late
        none 1 true 2 default 3
        early <n> <5> 2x 17
        bc71
        seven
        true true 2
        sum 7
        7 7 yes null 1 true
        System.Int32
        7

        """);

    /// <summary>
    /// A type that a <c>String</c> converts to makes no difference, unless it is the one that is expected.
    /// </summary>
    [Fact]
    public Task ValueOfASupertypeOfString_BecomesText() => AssertRunsAsync("""
        func Text(value: String): String = "Text $value"
        func Test(any: Any?, comparable: IComparable?, name: String?) {
            let left = any ?? "none"
            let right = name ?? any
            let other: String = comparable ?? "none"
            Print("${left.Length} ${right?.Length} ${other.Length} ${Text(any ?? "none")}")

            let kept: Any? = any ?? "none"
            let same: IComparable = comparable ?? "none"
            Print("${kept?.GetType()} ${same.GetType()}")
            Print(any ?? "none")
        }
        func Narrowed(any: Any, name: String?) {
            if any is Int {
                let text: String = name ?? any
                Print("${text.Length} ${Text(name ?? any)}")
            }
        }

        func Main() {
            Test(2.5, 'c', null)
            Test(null, null, null)
            Test(true, 4L, "Ann")
            Narrowed(12, null)
        }
        """,
        """
        3 3 1 Text 2.5
        System.Double System.Char
        2.5
        4 null 4 Text none
        System.String System.String
        none
        4 3 1 Text true
        System.Boolean System.Int64
        true
        2 Text 12

        """);

    /// <summary>
    /// An overload that takes both operands as they are comes first, also one that is not the closest to a <c>String</c>.
    /// </summary>
    [Fact]
    public Task Overload_TakesTextOnlyWhereNoOtherFits() => AssertRunsAsync("""
        func Any(value: Any?): String = "Any ${value?.GetType()}"
        func Any(value: String): String = "String"
        func Text(value: Int): String = "Int"
        func Text(value: String): String = "String $value"
        func Text(value: String, more: Any): String = "two"
        func Outer(value: Any): String = "outer"
        func Close(value: IComparable): String = "IComparable ${value.GetType()}"
        func Close(value: Any): String = "Any"
        func Close(value: String): String = "String"
        class Members {
            func Outer(value: String): String = "member"
            func Outer(value: Int): String = "Int"
            func Test(n: Int?) {
                Print("${Outer(n ?? "x")} ${self.Outer(n ?? "x")}")
            }
        }
        class Made {
            let How: String
            init(value: Bool) { How = "Bool" }
            init(value: String?) { How = "String? $value" }
        }

        func Main() {
            let n: Int? = 5
            let none: Int? = null
            let name: String? = null
            Print("${Any(n ?? "x")} ${Any(n == 5 ? (n ?? "x") : "y")} ${Any(name ?? none)}")
            Print("${Text(n ?? "x")} ${Text(none ?? "x")} ${Text(n == 5 ? (n ?? "x") : "y")} ${Text(none ?? "x", 1)}")
            Members().Test(5)
            let any: Any? = 2.5
            let comparable: IComparable? = 7
            Print("${Any(any ?? "x")} ${Any(comparable ?? "x")} ${Text(any ?? "x")} ${Close(comparable ?? "x")}")
            Print("${Made(n ?? "x").How} ${Made(name ?? none).How}")
            Print(String.Concat(n ?? "x", none ?? "y"))
            Print(System.Text.StringBuilder(n ?? "x").Append(none ?? "y").ToString())
        }
        """,
        """
        Any System.Int32 Any System.Int32 Any null
        String 5 String x String 5 two
        outer member
        Any System.Double Any System.Int32 String 2.5 IComparable System.Int32
        String? 5 String? null
        5y
        5y

        """);

    /// <summary>
    /// The text is that of a template, which does not depend on the culture and is never null.
    /// </summary>
    [Theory]
    [InlineData("Double", "2.5")]
    [InlineData("Float", "-1.5f")]
    [InlineData("Char", "'c'")]
    [InlineData("Bool", "true")]
    [InlineData("Point", "Point(1, 2.5)")]
    [InlineData("Plain", "Plain()")]
    [InlineData("Money", "Money()")]
    [InlineData("DayOfWeek", "DayOfWeek.Friday")]
    [InlineData("DateTime", "DateTime(2024, 1, 15)")]
    [InlineData("Decimal", "Decimal(2.5)")]
    [InlineData("Formatted", "Formatted()")]
    [InlineData("Label", "FormattedLabel.Create()")]
    [InlineData("Convertible", "Convertible()")]
    [InlineData("Silent", "Silent()")]
    [InlineData("SilentFormat", "SilentFormat()")]
    [InlineData("SilentValue", "SilentValue()")]
    public Task Text_IsThatOfATemplate(string type, string value) => AssertRunsAsync($$"""
        struct Point(let X: Int, let Y: Double)
        class Plain { override func ToString(): String = "plain" }
        class Money : IFormattable {
            override func ToString(format: String?, provider: IFormatProvider?): String = "money"
            override func ToString(): String = "not this"
        }
        func Check(value: {{type}}?, present: {{type}}, name: String?) {
            let left = value ?? "none"
            let right = name ?? present
            let maybe = name ?? value
            Print("${left == (value == null ? "none" : "$present")} ${right == "$present"} ${value == null ? maybe == null : maybe == "$value"} ${left is Any}")
        }
        func Main() {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo("de-DE")
            let value: {{type}} = {{value}}
            Check(value, value, null)
            Check(null, value, null)
        }
        """,
        """
        true true true true
        true true true true

        """, WithLibrary);

    /// <summary>
    /// The method that gives the text of a smart-cast struct runs on its object, as it does in a template.
    /// </summary>
    [Fact]
    public Task SmartCastStruct_GivesTheTextOfItsObject() => AssertRunsAsync("""
        interface Counted { func Next(): Int }
        struct Counter(var N: Int) : Counted, IFormattable {
            override mutating func Next(): Int { N += 1; return N }
            override mutating func ToString(format: String?, provider: IFormatProvider?): String { N += 1; return "C$N" }
        }
        func Show(value: Counted?, name: String?) {
            if value is Counter? {
                Print(value ?? "none")
                let left = value ?? "none"
                let right = name ?? value
                Print("$left $right $value")
            }
            Print(value?.Next())
        }
        func Main() {
            Show(Counter(0), null)
            Show(null, null)
        }
        """,
        """
        C1
        C2 C3 C4
        5
        none
        none null null
        null

        """);
}
