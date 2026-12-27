using Silk.Compiler.Binding;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>ToString()</c>, which is a <c>String</c> on every value, also where an override returns null (section 3.1).
/// </summary>
public sealed class ToStringTests
{
    private const string Types = """
        class Inheriting : Quiet() { func Text(): String = ToString() }
        class Relaying : Quiet() { override func ToString(): String = super.ToString() }
        class Own { override func ToString(): String = Nulls.Text() }
        struct Point(let X: Int) { override func ToString(): String = Nulls.Text() }
        func AsAny(value: Any): Any = value
        func Maybe(value: Quiet?): Quiet? = value

        """;

    [Theory]
    [InlineData("Quiet().ToString()")]
    [InlineData("QuietChild().ToString()")]
    [InlineData("Quiet.Create().ToString()")]
    [InlineData("Silent().ToString()")]
    [InlineData("SilentValue().ToString()")]
    [InlineData("AsAny(Quiet()).ToString()")]
    [InlineData("AsAny(SilentValue()).ToString()")]
    [InlineData("AsAny(Point(1)).ToString()")]
    [InlineData("Inheriting().ToString()")]
    [InlineData("Inheriting().Text()")]
    [InlineData("Relaying().ToString()")]
    [InlineData("Own().ToString()")]
    [InlineData("Point(1).ToString()")]
    [InlineData("Maybe(Quiet())?.ToString()")]
    [InlineData("Print(Quiet().ToString())")]
    [InlineData("Print(\"${Quiet().ToString()}\")")]
    [InlineData("Print(\"a\" + Quiet().ToString())")]
    [InlineData("let text = 1 < 2 ? Quiet().ToString() : \"a\"")]
    [InlineData("let comparable: IComparable = Quiet(); comparable.ToString()")]
    public async Task CallThatReturnsNull_Throws(string statement)
    {
        var result = await RunAsync($"{Types}func Main() {{\nPrint(\"start\")\n{statement}\nPrint(\"end\")\n}}", options: WithLibrary);

        Assert.IsType<NullReferenceException>(result.Exception);
        Assert.Equal(BoundNotNullExpression.Message, result.Exception.Message);
        Assert.Equal("start\n", result.Output);
    }

    [Fact]
    public Task TextOfAValueWhoseToStringReturnsNull_IsEmpty() => AssertRunsAsync($$"""
        {{Types}}
        func Main() {
            let quiet = Quiet()
            let own = Own()
            let point = Point(1)
            let any = AsAny(quiet)
            Print(quiet)
            Print("[$quiet$own$point$any${Quiet.Create()}]")
            Print("[" + quiet + own + point + "]")
        }
        """, "\n[]\n[]\n", WithLibrary);

    [Fact]
    public Task Call_HasTheTypeStringOnEveryValue() => AssertRunsAsync($$"""
        {{Types}}
        class Plain
        struct Size(let Width: Int)
        interface Named { func Name(): String }
        class Person : Named { override func Name(): String = "Ann"; override func ToString(): String = Name() }
        func Main() {
            let named: Named = Person()
            let version: IComparable = Version("1.2")
            let texts = "${5.ToString().Length} ${true.ToString().Length} ${"abc".ToString().Length} ${DayOfWeek.Friday.ToString().Length}"
            Print(texts)
            Print("${named.ToString().Length} ${version.ToString().Length} ${Plain().ToString().Length}")
            Print("${Size(3).ToString().Length} ${AsAny(Size(3)).ToString().Length} ${Guid().ToString().Length}")
            var tally = Tally()
            Print("${tally.ToString()} ${tally.ToString()} ${tally.Count}")
            Print(Maybe(null)?.ToString() ?? "none")
        }
        """, "1 4 3 6\n3 3 5\n13 13 36\n1 2 2\nnone\n", WithLibrary);

    /// <summary>
    /// The method of <c>Any</c> that it overrides returns a <c>String</c> (rule 4.9.1), whatever a .NET base class says.
    /// </summary>
    [Theory]
    [InlineData("class C { override func ToString(): String? = null }", 37, "Any")]
    [InlineData("class C : Quiet() { override func ToString(): String? = null }", 47, "Quiet")]
    [InlineData("struct C(let X: Int) { override func ToString(): String? = null }", 50, "Any")]
    public void OverrideThatMayReturnNull_IsAnError(string type, int column, string overridden) => AssertDiagnostics(
        WithLibrary,
        $"{type}\nfunc Main() {{ }}",
        $"SILK2126 1:{column}: 'ToString' returns 'String?', but '{overridden}.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it");
}
