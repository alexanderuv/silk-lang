using System.Globalization;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The text form of .NET values (section 3.8): <c>Print(x)</c>, <c>"$x"</c> and <c>"" + x</c> agree on
/// it, and it does not depend on the current culture or on the type the value is held as.
/// </summary>
public sealed class TextFormTests
{
    [Theory]
    [InlineData("DayOfWeek", "DayOfWeek.Monday", "Monday")]
    [InlineData("DateTime", "DateTime(2024, 1, 15)", "01/15/2024 00:00:00")]
    [InlineData("Decimal", "Decimal(5)", "5")]
    [InlineData("Decimal", "Decimal(2.5)", "2.5")]
    [InlineData("TimeSpan", "TimeSpan(1, 2, 3)", "01:02:03")]
    [InlineData("Guid", "Guid.Empty", "00000000-0000-0000-0000-000000000000")]
    [InlineData("System.Drawing.Point", "System.Drawing.Point(1, 2)", "{X=1,Y=2}")]
    [InlineData("System.Text.StringBuilder", "System.Text.StringBuilder(\"built\")", "built")]
    [InlineData("Version", "Version(1, 2)", "1.2")]
    [InlineData("Random", "Random(1)", "System.Random")]
    [InlineData("Formatted", "Formatted()", "format none, culture ''")]
    [InlineData("Label", "Label()", "label")]
    [InlineData("Label", "FormattedLabel.Create()", "formatted label")]
    [InlineData("Convertible", "Convertible()", "own text")]
    [InlineData("FormattedTally", "FormattedTally()", "formatted 1")]
    [InlineData("Tally", "Tally()", "1")]
    [InlineData("Silent", "Silent()", "")]
    [InlineData("SilentFormat", "SilentFormat()", "")]
    [InlineData("SilentValue", "SilentValue()", "")]
    [InlineData("Any", "1.5", "1.5")]
    [InlineData("Any", "1.5f", "1.5")]
    [InlineData("Any", "-7L", "-7")]
    [InlineData("Any", "'c'", "c")]
    [InlineData("Any", "\"text\"", "text")]
    [InlineData("Any", "true", "true")]
    [InlineData("Any", "false", "false")]
    [InlineData("IComparable", "true", "true")]
    [InlineData("ValueType", "true", "true")]
    [InlineData("IFormattable", "1.5", "1.5")]
    [InlineData("Any", "NInt(5)", "5")]
    [InlineData("Any", "DateTime(2024, 1, 15)", "01/15/2024 00:00:00")]
    [InlineData("Enum", "DayOfWeek.Friday", "Friday")]
    [InlineData("Any", "Convertible()", "own text")]
    [InlineData("Any", "Silent()", "")]
    [InlineData("IFormattable", "SilentFormat()", "")]
    public async Task Value_HasOneText_InAnyCulture(string type, string value, string expected)
    {
        var result = await RunAsync($$"""
            func Show(x: {{type}}) {
                Print(x)
                Print("$x")
                Print("" + x)
                Print("<$x>")
                Print("<" + x + ">")
                var s = "<"
                s += x
                Print(s)
            }
            func Main() {
                Show({{value}})
            }
            """, CultureInfo.GetCultureInfo("de-DE"), options: WithLibrary);

        Assert.Null(result.Exception);
        Assert.Equal($"{expected}\n{expected}\n{expected}\n<{expected}>\n<{expected}>\n<{expected}\n", result.Output);
    }

    [Theory]
    [InlineData("String", "Text")]
    [InlineData("Any", "Object")]
    [InlineData("Any", "Text")]
    [InlineData("System.Text.StringBuilder", "Builder")]
    [InlineData("Piece", "Piece")]
    [InlineData("Formatted", "Formatted")]
    [InlineData("IComparable", "Comparable")]
    public Task NullReference_IsNull(string type, string member) => AssertRunsAsync($$"""
        func Show(x: {{type}}) {
            Print(x)
            Print("$x")
            Print("" + x)
            Print("<$x>")
            var s = "<"
            s += x
            Print(s + x)
        }
        func Main() {
            Show(Nulls.{{member}}())
            Print(Nulls.{{member}}())
        }
        """, "null\nnull\nnull\n<null>\n<nullnull\nnull\n", WithLibrary);

    /// <summary>
    /// A value in a nullable type has the text that it has without the <c>?</c>, and null is <c>null</c>, however the value is held.
    /// </summary>
    [Theory]
    [InlineData("String?", "\"text\"", "text")]
    [InlineData("Int?", "-5", "-5")]
    [InlineData("Long?", "5", "5")]
    [InlineData("UInt8?", "200", "200")]
    [InlineData("NInt?", "NInt(5)", "5")]
    [InlineData("Bool?", "true", "true")]
    [InlineData("Bool?", "false", "false")]
    [InlineData("Char?", "'c'", "c")]
    [InlineData("Double?", "1.5", "1.5")]
    [InlineData("Float?", "1.5f", "1.5")]
    [InlineData("Any?", "1.5", "1.5")]
    [InlineData("Any?", "true", "true")]
    [InlineData("IFormattable?", "1.5", "1.5")]
    [InlineData("DayOfWeek?", "DayOfWeek.Monday", "Monday")]
    [InlineData("Decimal?", "Decimal(2.5)", "2.5")]
    [InlineData("DateTime?", "DateTime(2024, 1, 15)", "01/15/2024 00:00:00")]
    [InlineData("System.Drawing.Point?", "System.Drawing.Point(1, 2)", "{X=1,Y=2}")]
    [InlineData("FormattedTally?", "FormattedTally()", "formatted 1")]
    [InlineData("Tally?", "Tally()", "1")]
    [InlineData("SilentValue?", "SilentValue()", "")]
    [InlineData("Silent?", "Silent()", "")]
    [InlineData("Version?", "Version(1, 2)", "1.2")]
    [InlineData("Plain?", "Plain(1.5, null)", "Plain(X=1.5, Next=null)")]
    [InlineData("Named?", "Named()", "own")]
    [InlineData("Shown?", "Shown(1)", "formatted none ''")]
    [InlineData("Shape?", "Circle(null)", "Circle")]
    [InlineData("Circle?", "Circle(\"c\")", "Circle")]
    [InlineData("(Int?)?", "7", "7")]
    public async Task NullableValue_HasTheTextOfItsValue_OrNull(string type, string value, string expected)
    {
        var result = await RunAsync($$"""
            struct Plain(let X: Double, let Next: String?)
            struct Named { override func ToString(): String = "own" }
            struct Shown(let X: Int) : IFormatsItself
            interface Shape { let Name: String? }
            class Circle(override let Name: String?) : Shape { override func ToString(): String = "Circle" }
            struct Box(let Item: {{type}})

            func Make(has: Bool): {{type}} { return has ? {{value}} : null }
            func Show(has: Bool) {
                let x = Make(has)
                Print(x)
                Print("$x")
                Print("" + x)
                var s = "<"
                s += x
                Print(s + x + ">")
                Print(Box(x))
                let any: Any? = x
                Print("$any")
                Print(has ? x : null)
                Print(when { has -> { let held = x; held }; else -> Make(has) })
                let branch: Any? = if has { x } else { null }
                Print(branch)
            }
            func Main() {
                Show(true)
                Show(false)
            }
            """, CultureInfo.GetCultureInfo("de-DE"), options: WithLibrary);

        Assert.Null(result.Exception);
        Assert.Equal(TextOf(expected) + TextOf("null"), result.Output);

        static string TextOf(string text)
            => $"{text}\n{text}\n{text}\n<{text}{text}>\nBox(Item={text})\n{text}\n{text}\n{text}\n{text}\n";
    }

    [Fact]
    public Task Null_IsPrinted_AfterWhatGivesItRuns() => AssertRunsAsync("""
        func Say(name: String): String? { Print(name); return null }
        func Count(): Int? { Print("count"); return null }
        func Main() {
            Print(null)
            Print("${null}")
            Print("a" + null + 'b')
            var s = "<"
            s += null
            Print("$s ${null}")
            Print(if s.Length > 1 { Print("branch"); null } else { null })
            Print("${Say("first")} ${Count()} " + Say("last"))
        }
        """, "null\nnull\nanullb\n<null null\nbranch\nnull\nfirst\ncount\nlast\nnull null null\n");

    [Fact]
    public Task Array_HasTheNameOfItsType() => AssertRunsAsync("""
        func Main() {
            let numbers = Arrays.Numbers()
            Print(numbers)
            Print("$numbers" + numbers)
            Print(Nulls.Array())
            let held: Any = numbers
            Print(held)
        }
        """, "System.Int32[]\nSystem.Int32[]System.Int32[]\nnull\nSystem.Int32[]\n", WithLibrary);

    [Theory]
    [InlineData("Silent()")]
    [InlineData("SilentFormat()")]
    [InlineData("SilentValue()")]
    public Task NoText_IsTheEmptyString(string value) => AssertRunsAsync($$"""
        func Main() {
            let template = "${{{value}}}"
            let sum = "" + {{value}}
            Print(template.Length + sum.Length)
            Print(template)
        }
        """, "0\n\n", WithLibrary);

    [Fact]
    public async Task ToString_FollowsTheCurrentCulture_UnlikeTheTextForm()
    {
        var result = await RunAsync("""
            func Main() {
                Print(3.5.ToString())
                Print(System.Text.StringBuilder().Append(3.5))
                Print(DateTime(2024, 1, 15).ToString())
                Print(true.ToString())
                Print(3.5)
                Print(Decimal(3.5))
            }
            """, CultureInfo.GetCultureInfo("de-DE"));

        Assert.Equal("3,5\n3,5\n15.01.2024 00:00:00\nTrue\n3.5\n3.5\n", result.Output);
    }

    [Fact]
    public Task Value_IsEvaluatedOnce_InSourceOrder() => AssertRunsAsync("""
        func Next(name: String): Any {
            Print(name)
            return name.Length
        }
        func Day(name: String): DateTime {
            Print(name)
            return DateTime(2024, 1, name.Length)
        }
        func Main() {
            Print("${Next("a")} ${Day("bb")} ${Next("ccc")}" + Next("dddd"))
        }
        """, "a\nbb\nccc\ndddd\n1 01/02/2024 00:00:00 34\n");

    [Fact]
    public Task Struct_DoesNotChange() => AssertRunsAsync("""
        func Main() {
            var tally = Tally()
            Print("$tally$tally" + tally)
            var formatted = FormattedTally()
            Print("$formatted$formatted")
            let held: Any = tally
            Print(held)
            Print("${tally.Count} ${formatted.Count}")
        }
        """, "111\nformatted 1formatted 1\n1\n0 0\n", WithLibrary);

    [Fact]
    public Task Members_AreTurnedIntoText() => AssertRunsAsync("""
        func Main() {
            let sb = System.Text.StringBuilder("abc")
            Print("${sb[1]} ${sb.Length} ${Arrays.Days()[1]} ${Arrays.Flags()[0]} ${Decimal.MaxValue}")
            Print(Fields.Origin)
            Print(TimeSpan.Zero)
        }
        """, "b 3 Friday true 79228162514264337593543950335\nSystem.Spot\n00:00:00\n", WithLibrary);

    [Fact]
    public Task Print_OfAConditional_PrintsTheBranchThatRuns_WhateverTheOtherIs() => AssertRunsAsync("""
        func Show(x: Any) { Print(x) }
        func Test(c: Bool, n: Int) {
            Print(c ? 1 : "a")
            Print(if c { true } else { 2.5 })
            Print(when n { 1 -> 'c'; 2 -> { let day = DayOfWeek.Friday; day }; else -> Decimal(3) })
            Print(c ? 'A' : 1)
            Print(value: c ? n == 1 ? 1.5f : "b" : Guid.Empty)
            Print(if c { Nulls.Text() } else { Nulls.Object() })
            Show(c ? 'A' : 1)
        }
        func Early(c: Bool) {
            Print(c ? 5 : return)
        }
        func Main() {
            Test(true, 1)
            Test(false, 2)
            Test(true, 3)
            Early(true)
            Early(false)
        }
        """, "1\ntrue\nc\n65\n1.5\nnull\nA\n" +
             "a\n2.5\nFriday\n1\n00000000-0000-0000-0000-000000000000\nnull\n1\n" +
             "1\ntrue\n3\n65\nb\nnull\nA\n5\n", WithLibrary);

    /// <summary>
    /// The locals are <c>f = 0.1f</c>, whose text as a <c>Double</c> is another one, <c>d = 0.5</c>,
    /// <c>n = 7</c> and <c>x</c>, an <c>Any</c> that holds <c>"x"</c>.
    /// </summary>
    [Theory]
    [InlineData("c ? f : d", "0.10000000149011612")]
    [InlineData("(c ? f : d)", "0.10000000149011612")]
    [InlineData("if c { f } else { d }", "0.10000000149011612")]
    [InlineData("when { c -> f; else -> d }", "0.10000000149011612")]
    [InlineData("when c { true -> { let held = f; held }; false -> d }", "0.10000000149011612")]
    [InlineData("c ? 'a' : n", "97")]
    [InlineData("if c { 'a' } else { n }", "97")]
    [InlineData("when { c -> 'a'; else -> n }", "97")]
    [InlineData("c ? 'a' : 1", "97")]
    [InlineData("c ? 1 : 2.5", "1")]
    [InlineData("c ? c ? f : 1 : d", "0.10000000149011612")]
    [InlineData("!c ? return : c ? f : d", "0.10000000149011612")]
    [InlineData("c ? f : return", "0.1")]
    [InlineData("c ? f : x", "0.1")]
    [InlineData("!c ? x : c ? f : d", "0.10000000149011612")]
    public Task Conditional_WithACommonType_HasTheSameTextEverywhere(string conditional, string expected) => AssertRunsAsync($$"""
        func Main() {
            let c = true
            let f = 0.1f
            let d = 0.5
            let n = 7
            let x: Any = "x"
            Print({{conditional}})
            Print("${{{conditional}}}")
            Print("" + ({{conditional}}))
            let value = {{conditional}}
            Print(value)
        }
        """, $"{expected}\n{expected}\n{expected}\n{expected}\n");

    /// <summary>
    /// The operands of a <c>??</c> count as branches. The locals are those of
    /// <see cref="Conditional_WithACommonType_HasTheSameTextEverywhere"/>, without <c>x</c>, and the two <c>Float?</c>
    /// <c>some = 0.1f</c> and <c>none = null</c>. The second overload of <c>Print</c> makes the call choose among several by
    /// trial bindings.
    /// </summary>
    [Theory]
    [InlineData("c ? f : \"a\"", "0.1")]
    [InlineData("c ? 'a' : \"a\"", "a")]
    [InlineData("!c ? \"a\" : c ? f : d", "0.10000000149011612")]
    [InlineData("if c { if c { f } else { d } } else { \"a\" }", "0.10000000149011612")]
    [InlineData("when { !c -> \"a\"; c -> { let held = f; c ? held : d }; else -> n }", "0.10000000149011612")]
    [InlineData("c ? f : c ? d : \"a\"", "0.1")]
    [InlineData("c ? c ? f : \"a\" : c ? f : d", "0.1")]
    [InlineData("!c ? c ? f : \"a\" : c ? f : d", "0.10000000149011612")]
    [InlineData("c ? (c ? f : n) : d", "0.1")]
    [InlineData("!c ? d : (c ? f : n)", "0.1")]
    [InlineData("if c { if c { f } else { n } } else { d }", "0.1")]
    [InlineData("if !c { d } else if c { f } else { n }", "0.1")]
    [InlineData("when { !c -> d; else -> when { c -> f; else -> n } }", "0.1")]
    [InlineData("!c ? d : !c ? d : c ? f : n", "0.1")]
    [InlineData("!c ? (c ? f : n) : c ? f : d", "0.10000000149011612")]
    [InlineData("c ? f : !c ? d : (c ? f : n)", "0.1")]
    [InlineData("c ? some ?? \"a\" : d", "0.1")]
    [InlineData("none ?? (c ? f : \"a\")", "0.1")]
    [InlineData("none ?? (c ? f : d)", "0.10000000149011612")]
    public Task PrintOfAConditional_WithoutACommonType_PrintsABranchAsItsOwnType(string conditional, string expected) => AssertRunsAsync($$"""
        func Print(first: Int, second: Int) {}
        func Main() {
            let c = true
            let f = 0.1f
            let d = 0.5
            let n = 7
            let some: Float? = 0.1f
            let none: Float? = null
            Print({{conditional}})
        }
        """, $"{expected}\n");

    [Fact]
    public Task Conditional_WithTheExpectedTypeAny_KeepsTheTypeOfEachBranch() => AssertRunsAsync("""
        func Show(x: Any) { Print(x) }
        func Main() {
            let c = true
            let f = 0.1f
            let d = 0.5
            let a: Any = c ? f : d
            Print(a)
            let nested: Any = !c ? "a" : c ? f : d
            Print(nested)
            Show(c ? f : d)
        }
        """, "0.1\n0.1\n0.1\n");

    [Theory]
    [InlineData("Print(\"${true ? 1 : \"a\"}\")", "SILK2034 2:15: The branches of '? :' have incompatible types 'Int' and 'String'")]
    [InlineData("Print(\"\" + (true ? 1 : \"a\"))", "SILK2034 2:18: The branches of '? :' have incompatible types 'Int' and 'String'")]
    [InlineData("Print(true ? 1 : Print(2))", "SILK2016 2:18: An expression of type 'Unit' does not produce a value")]
    [InlineData("Print(true ? return : return)", "SILK2016 2:7: An expression of type 'Nothing' does not produce a value")]
    [InlineData("Print(if true { 1 })", "SILK2033 2:7: 'if' must have an 'else' branch when its value is used")]
    [InlineData("Print(DateTime(2024, 1, 15) + \"\")", "SILK2020 2:29: Operator '+' cannot be applied to operands of type 'DateTime' and 'String'")]
    public void ConditionalOrOperator_WithoutAText_IsAnError(string statement, string expected)
        => AssertDiagnostics($"func Main() {{\n{statement}\n}}", expected);
}
