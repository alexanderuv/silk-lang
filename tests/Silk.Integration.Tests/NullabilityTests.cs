using Silk.Compiler;
using Silk.Compiler.Text;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// .NET members that say whether they may be null, and those that say nothing, until the
/// compiler supports nullable values.
/// </summary>
public sealed class NullabilityTests
{
    private static string Unsupported(string position, string member)
        => $"SILK2089 {position}: '{member}' may return null, and nullable values are not yet supported by the compiler";

    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/> that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts what is wrong in a <c>Main</c> of <paramref name="statements"/>, which start on line 2.
    /// </summary>
    private static void AssertErrors(string statements, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statements}\n}}", expected);

    [Fact]
    public Task NullableValue_IsDiscarded() => AssertBodyRunsAsync("""
        let person = Person()
        person.Find("Ada")
        if person.Age > 0 { person.Find("Bob") } else { person.Nickname }
        when person.Age {
            36 -> person.Find("Cy")
            else -> person.Alias
        }
        for i in 0..<1 { person.Find("Di") }
        (person.Find("Ed"))
        true ? person.Find("Flo") : person.Find("Gus")
        (if false { person.Find("Hal") } else { person.Find("Ida") })
        person.Nickname
        person.Alias
        Person.Species
        Person.Current
        Print("done")
        """, "find Ada\nfind Bob\nfind Cy\nfind Di\nfind Ed\nfind Flo\nfind Ida\ndone\n");

    [Fact]
    public Task NullableMember_IsAssigned() => AssertBodyRunsAsync("""
        let person = Person()
        person.Nickname = "Countess"
        person.Alias = person.Name
        Person.Current = person
        person.Name = "Grace"
        Print(person.Name)
        """, "Grace\n");

    [Theory]
    [InlineData("let x = person.Find(\"a\")", "2:16", "Person.Find")]
    [InlineData("let x: Person = person.Find(\"a\")", "2:24", "Person.Find")]
    [InlineData("let x: Any = person.Nickname", "2:21", "Person.Nickname")]
    [InlineData("var x: String; x = person.Alias", "2:27", "Person.Alias")]
    [InlineData("person.Title = person.Nickname", "2:23", "Person.Nickname")]
    [InlineData("person.Nickname = person.Nickname", "2:26", "Person.Nickname")] // The target can be null, but the value is used
    [InlineData("person.Find(\"a\").Name", "2:8", "Person.Find")]
    [InlineData("person.Find(\"a\").Find(\"b\")", "2:8", "Person.Find")]
    [InlineData("Person.Current.Name", "2:8", "Person.Current")]
    [InlineData("Person.Current.Name = \"a\"", "2:8", "Person.Current")]
    [InlineData("Person.Current.Find(\"a\")", "2:8", "Person.Current")]
    [InlineData("person.Alias.Length", "2:8", "Person.Alias")]
    [InlineData("person.Nickname += \"a\"", "2:8", "Person.Nickname")]
    [InlineData("person.Alias += \"a\"", "2:8", "Person.Alias")]
    [InlineData("Print(person.Email)", "2:14", "Person.Email")]
    [InlineData("Print(person.Friend())", "2:14", "Person.Friend")]
    [InlineData("Print(Person.Species)", "2:14", "Person.Species")]
    [InlineData("Print(person.Lines())", "2:14", "Person.Lines")]
    [InlineData("Print(Legacy.Marked())", "2:14", "Legacy.Marked")]
    [InlineData("Print(Legacy.Inner.Maybe())", "2:20", "Inner.Maybe")]
    [InlineData("Print(\"${person.Nickname}\")", "2:17", "Person.Nickname")]
    [InlineData("Print(\"a\" + person.Nickname)", "2:20", "Person.Nickname")]
    [InlineData("Print(person.Nickname == \"a\")", "2:14", "Person.Nickname")]
    [InlineData("Print(person.Nickname?.Length)", "2:14", "Person.Nickname")]
    [InlineData("Print(Person.LengthOf(person.Nickname))", "2:30", "Person.Nickname")]
    [InlineData("Print(Math.Max(1, person.Nickname.Length))", "2:26", "Person.Nickname")]
    [InlineData("Print(true ? \"a\" : person.Nickname)", "2:27", "Person.Nickname")]
    [InlineData("let x = if true { person.Nickname } else { \"a\" }", "2:26", "Person.Nickname")]
    [InlineData("let x = when { true -> person.Nickname; else -> \"a\" }", "2:31", "Person.Nickname")]
    [InlineData("when person.Nickname { \"a\" -> { }; else -> { } }", "2:13", "Person.Nickname")]
    [InlineData("when \"a\" { person.Nickname -> { }; else -> { } }", "2:19", "Person.Nickname")]
    [InlineData("(person.Nickname + \"a\")", "2:9", "Person.Nickname")]
    [InlineData("true ? person.Nickname.Length : 1", "2:15", "Person.Nickname")]
    public void OtherUseOfANullableValue_IsAnErrorAtTheMember(string statement, string position, string member)
        => AssertDiagnostics(WithLibrary, $"func F(person: Person) {{\n{statement}\n}}\nfunc Main() {{ }}", Unsupported(position, member));

    [Fact]
    public void NullableValue_CannotBeReturnedOrBeADefault() => AssertDiagnostics(WithLibrary, """
        func Block(): String {
            return Console.ReadLine()
        }
        func Expression(): String = Console.ReadLine()
        func Inferred() = Console.ReadLine()
        func Default(text: String = Console.ReadLine()) { }
        func Main() {
            Print(Inferred())
        }
        """,
        Unsupported("2:20", "Console.ReadLine"),
        Unsupported("4:37", "Console.ReadLine"),
        Unsupported("5:27", "Console.ReadLine"),
        Unsupported("6:37", "Console.ReadLine"));

    [Fact]
    public Task MemberMarkedAsNotNull_IsUsed() => AssertBodyRunsAsync("""
        let person = Person()
        Print(person.Name.Length)
        Print(person.Phone.Length)
        Print(person.Self().Title)
        Print(person.Parts().Length)
        """, "3\n3\nDr\n2\n");

    [Fact]
    public Task MemberOfAny_HasItsSignature_WhateverItsTypeSays() => AssertBodyRunsAsync("""
        let person = Person()
        let text: String = person.ToString()
        Print(text.Length)
        Print(person.GetType().Name)
        let any: Any = person
        Print(any.ToString())
        Print(5.ToString().Length)
        """, "3\nPerson\nAda\n1\n");

    [Fact]
    public Task NonNullValue_IsPassedForANullableParameter() => AssertBodyRunsAsync("""
        let person = Person()
        Print(Person.LengthOf("four"))
        Print(Person.Describe("a"))
        Print(Person.Describe(5))
        Print(Person.Describe(DayOfWeek.Friday))
        Print("a".Equals("a"))
        """, "4\nString a\nInt32 5\nDayOfWeek Friday\ntrue\n");

    [Fact]
    public void NullableValueType_IsNotYetSupported() => AssertErrors("""
        Library.TakesNullable(1)
        Person().Height
        Person().Height = 180
        """,
        "SILK2068 2:9: 'Library.TakesNullable' needs Nullable<T>, which is not yet supported by the compiler",
        "SILK2068 3:10: 'Person.Height' needs Nullable<T>, which is not yet supported by the compiler",
        "SILK2068 4:10: 'Person.Height' needs Nullable<T>, which is not yet supported by the compiler");

    [Fact]
    public void NullLiteral_IsNotYetSupported() => AssertErrors("""
        Person.LengthOf(null)
        Person().Nickname = null
        """,
        "SILK2015 2:17: The 'null' literal is not yet supported by the compiler",
        "SILK2015 3:21: The 'null' literal is not yet supported by the compiler");

    [Fact]
    public async Task ValueOfAMemberWithoutAnnotations_IsUsedAsNotNull_WithoutAWarning()
    {
        const string Source = """
            func Main() {
                let text: String = Legacy.Something()
                Print(text.Length)
                let missing = Legacy.Nothing()
                Print(Legacy.IsNull(missing))
                Print(Legacy.IsNull(Legacy().Field))
                Print(Legacy.IsNull(Legacy.Inner.Nothing()))
            }
            """;
        Assert.Empty(new Compilation(SourceText.From(Source), "program", WithLibrary)
            .Compile(new InMemoryAssemblyOutput()));
        await AssertRunsAsync(Source, "9\ntrue\ntrue\ntrue\n", WithLibrary);
    }

    [Fact]
    public async Task NullFromAMemberWithoutAnnotations_IsPrinted()
    {
        var result = await RunAsync("""
            func Main() {
                Print(Legacy.Nothing())
                Print("[${Legacy.Nothing()}]")
                Print("end")
            }
            """, options: WithLibrary);

        // The text of null has tests of its own.
        Assert.Null(result.Exception);
        Assert.EndsWith("]\nend\n", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Legacy.Nothing().Trim()")]
    [InlineData("Legacy.Nothing().ToString()")]
    [InlineData("Print(Legacy.Nothing().Length)")]
    [InlineData("Legacy().Next.Next = Legacy()")]
    [InlineData("Print(Legacy.IsNull(Legacy().Next.Field))")]
    public async Task MemberOfANullReference_Throws(string statement)
    {
        var result = await RunAsync($"func Main() {{\nPrint(\"start\")\n{statement}\nPrint(\"end\")\n}}", options: WithLibrary);

        Assert.IsType<NullReferenceException>(result.Exception);
        Assert.Equal("start\n", result.Output);
    }
}
