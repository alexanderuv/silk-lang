using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class StringTests
{
    [Fact]
    public async Task Template_InterpolatesIdentifiersAndExpressions()
    {
        await AssertRunsAsync("""
            func Main() {
                let name = "Silk"
                Print("Hello, $name! ${1 + 2} ${1 < 2}")
            }
            """, "Hello, Silk! 3 true\n");
    }

    [Theory]
    [InlineData("${N(\"a\", 1)}", "a", "1")]
    [InlineData("${N(\"a\", 1)}${N(\"b\", 2)}", "ab", "12")]
    [InlineData("<${N(\"a\", 1)}|${B(\"b\", true)}|${C(\"c\", 'x')}>", "abc", "<1|true|x>")]
    [InlineData("${N(\"a\", 1)},${N(\"b\", 2)},${N(\"c\", 3)},${N(\"d\", 4)},${N(\"e\", 5)}", "abcde", "1,2,3,4,5")]
    public async Task Template_EvaluatesEachPartOnceInOrder(string template, string order, string expected)
    {
        await AssertRunsAsync($$"""
            func N(label: String, value: Int): Int {
                Print(label)
                return value
            }
            func B(label: String, value: Bool): Bool {
                Print(label)
                return value
            }
            func C(label: String, value: Char): Char {
                Print(label)
                return value
            }
            func Main() {
                Print("{{template}}")
            }
            """, string.Concat(order.Select(label => $"{label}\n")) + expected + "\n");
    }

    [Theory]
    [InlineData("\"n=\" + 5", "n=5")]
    [InlineData("\"ok=\" + true", "ok=true")]
    [InlineData("\"a\" + \"b\"", "ab")]
    [InlineData("\"a\" + 1 + 2", "a12")]
    [InlineData("\"a\" + (1 + 2)", "a3")]
    [InlineData("\"neg=\" + -4", "neg=-4")]
    [InlineData("\"a\" + (\"b\" + 1.5) + (\"c\" + 'x') + \"${false}d\"", "ab1.5cxfalsed")]
    [InlineData("\"\" + \"\"", "")]
    public async Task Concatenation_ConvertsTheRightOperand(string expression, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                Print({{expression}})
            }
            """, expected + "\n");
    }

    [Fact]
    public async Task Concatenation_EvaluatesEachOperandOnceInOrder()
    {
        // Seven operands, nested and parenthesized, so the joined text goes through an array.
        await AssertRunsAsync("""
            func S(label: String): String {
                Print(label)
                return label
            }
            func N(label: String, value: Int): Int {
                Print(label)
                return value
            }
            func B(label: String, value: Bool): Bool {
                Print(label)
                return value
            }
            func C(label: String, value: Char): Char {
                Print(label)
                return value
            }
            func Main() {
                Print(S("a") + N("b", 1) + (S("c") + B("d", true)) + C("e", 'x') + "${N("f", 2)}" + N("g", 3))
            }
            """, "a\nb\nc\nd\ne\nf\ng\na1ctruex23\n");
    }

    [Fact]
    public async Task CompoundAssignment_AppendsTheTextOfEachValue()
    {
        await AssertRunsAsync("""
            func Main() {
                var s = "a"
                s += 1
                s += true
                s += 2.5
                Print(s)
            }
            """, "a1true2.5\n");
    }

    [Fact]
    public async Task TemplateAndConcatenationOfOneString_AreThatString()
    {
        await AssertRunsAsync("""
            func Main() {
                let t = "silk"
                Print("$t")
                Print("" + t)
                Print("" + t + "")
                Print("${""}$t")
            }
            """, "silk\nsilk\nsilk\nsilk\n");
    }

    [Theory]
    [InlineData("42", "42")]
    [InlineData("true", "true")]
    [InlineData("2.5", "2.5")]
    [InlineData("'c'", "c")]
    [InlineData("\"s\"", "s")]
    public async Task ConcatenationOfOneBlockValue_IsItsText(string value, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                let n = {{value}}
                let t: String = "" + when {
                    else -> { n }
                }
                Print(t)
            }
            """, expected + "\n");
    }

    [Theory]
    [InlineData("\"\" + if b { 1 } else { 2 }", "1")]
    [InlineData("\"\" + if b { 2.5 } else { 1.0 }", "2.5")]
    [InlineData("\"\" + if b { 'c' } else { 'd' }", "c")]
    [InlineData("\"${if b { true } else { false }}\"", "true")]
    [InlineData("\"${if b { \"s\" } else { \"t\" }}\"", "s")]
    [InlineData("\"${\"$n\"}\"", "7")]
    [InlineData("\"${\"${b}\"}\"", "true")]
    [InlineData("\"${\"${\"${'x'}\"}\"}\"", "x")]
    public async Task ConcatenationOfOneValue_IsItsText(string expression, string expected)
    {
        await AssertRunsAsync($$"""
            func Main() {
                let b = true
                let n = 7
                let t: String = {{expression}}
                Print(t)
            }
            """, expected + "\n");
    }

    [Fact]
    public async Task PrintTemplateAndConcatenation_AgreeOnEveryValue()
    {
        await AssertRunsAsync("""
            func Main() {
                let b = false
                let n = -12
                Print(b)
                Print("$b")
                Print("" + b)
                Print(n)
                Print("$n")
                Print("" + n)
            }
            """, "false\nfalse\nfalse\n-12\n-12\n-12\n");
    }

    [Fact]
    public async Task TemplateEdgeCases_Run()
    {
        await AssertRunsAsync("""
            func Main() {
                let x = 1
                Print("")
                Print("${x}")
                Print("$x$x$x$x$x$x")
                Print("cost: $5 and \$x")
                Print("${"inner $x"}!")
            }
            """, "\n1\n111111\ncost: $5 and $x\ninner 1!\n");
    }

    [Fact]
    public async Task DollarSelf_InsertsTheObjectInEveryKindOfMember()
    {
        await AssertRunsAsync(""""
            interface Labelled { func Label(): String = "label $self" }
            class Tag(let Name: String) : Labelled {
                var Own: String
                init { Own = "none"; Own = "own $self" }
                override func ToString(): String = "#$Name"
                func Show() {
                    let selfish = "me"
                    Print("$self")
                    Print("$self.Name, $self@Tag, $self's, $selfish")
                    Print("""raw $self\$self""")
                    Print("${"inner $self"} \$self $class $null $super")
                }
            }
            struct Point(var X: Int) : Labelled {
                var Size: Int get() = "$self".Length
                func Text(): String = "at $self"
                mutating func Move(): String {
                    X += 1
                    return "now $self"
                }
            }
            class Chain(var Depth: Int) {
                override func ToString(): String {
                    if Depth == 0 { return "end" }
                    Depth -= 1
                    return "<$self>"
                }
            }
            func Main() {
                let tag = Tag("a")
                tag.Show()
                Print(tag.Own)
                Print(tag.Label())
                var point = Point(1)
                Print(point.Text())
                Print(point.Move())
                Print(point.Size)
                Print(point.Label())
                Print(Chain(2))
            }
            """", """
            #a
            #a.Name, #a@Tag, #a's, me
            raw #a\#a
            inner #a $self $class $null $super
            own #a
            label #a
            at Point(X=1)
            now Point(X=2)
            10
            label Point(X=2)
            <<end>>

            """);
    }

    [Fact]
    public async Task RawStringTemplate_InterpolatesWithoutProcessingEscapes()
    {
        await AssertRunsAsync(""""
            func Main() {
                let name = "Silk"
                Print("""Hi $name, ${1 + 1}\n"quoted" ${"$"}name""")
            }
            """", "Hi Silk, 2\\n\"quoted\" $name\n");
    }

    [Fact]
    public async Task RawStringTemplate_CanSpanLines()
    {
        await AssertRunsAsync(""""
            func Main() {
                let n = 2
                Print("""a
            $n
            b""")
            }

            """", "a\n2\nb\n");
    }

    [Fact]
    public async Task StringBuiltAtRunTime_EqualsLiteral()
    {
        // Concatenation creates a new string object, so this checks value equality.
        await AssertRunsAsync("""
            func Main() {
                let n = 1
                let built = "a" + n
                Print(built == "a1")
                Print("${n}b" != "1b")
            }
            """, "true\nfalse\n");
    }
}
