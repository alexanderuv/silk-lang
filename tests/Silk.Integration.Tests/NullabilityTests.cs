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
        person.Motto
        Person.Species
        Person.Current
        Print("done")
        """, "find Ada\nfind Bob\nfind Cy\nfind Di\nfind Ed\nfind Flo\nfind Ida\ndone\n");

    [Fact]
    public Task NullableMember_IsAssigned() => AssertBodyRunsAsync("""
        let person = Person()
        person.Nickname = "Countess"
        person.Alias = person.Name
        person.Motto = person.Name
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
    [InlineData("Print(person.Motto)", "2:14", "Person.Motto")]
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
    public Task NullableIndexerAndElement_AreDiscardedAndAssigned() => AssertBodyRunsAsync("""
        let person = Person()
        person[0]
        person[0] = "one"
        let parts = person.Parts()
        parts[1]
        (parts[1])
        parts[1] = "b"
        true ? parts[0] : person[1]
        person.Rows()[0][1] = person["key"]
        person.Pages()[1] = "a b".Split(' ')
        person.Nicknames = parts
        Print(person.Nicknames.Length)
        """, "set 0 = one\n2\n");

    [Theory]
    [InlineData("Print(person[0])", "2:13", "Person.subscript")]
    [InlineData("let x = person[true]", "2:15", "Person.subscript")]
    [InlineData("person[0].Length", "2:7", "Person.subscript")]
    [InlineData("person[0] += \"a\"", "2:7", "Person.subscript")]
    [InlineData("Print(person.Parts()[0])", "2:21", "Array<String?>.subscript")]
    [InlineData("let x: String = person.Parts()[0]", "2:31", "Array<String?>.subscript")]
    [InlineData("person.Parts()[0].Length", "2:15", "Array<String?>.subscript")]
    [InlineData("person.Parts()[0] += \"a\"", "2:15", "Array<String?>.subscript")]
    [InlineData("Print(person.Nicknames[0])", "2:23", "Array<String?>.subscript")]
    [InlineData("Print(person.Aliases[0])", "2:21", "Array<String?>.subscript")]
    [InlineData("Print(person.Rows()[0][0])", "2:23", "Array<String?>.subscript")]
    [InlineData("Print(person.Pages()[0][0])", "2:21", "Array<Array<String>?>.subscript")]
    [InlineData("person.Pages()[0][0] = \"a\"", "2:15", "Array<Array<String>?>.subscript")]
    // What the array says is kept wherever its type is inferred.
    [InlineData("let parts = person.Parts(); Print(parts[0])", "2:40", "Array<String?>.subscript")]
    [InlineData("let parts = true ? Legacy.Items() : person.Parts(); Print(parts[0])", "2:64", "Array<String?>.subscript")]
    [InlineData("let parts = true ? person.Parts() : Legacy.Items(); Print(parts[0])", "2:64", "Array<String?>.subscript")]
    [InlineData("Print(Parts()[0])", "2:14", "Array<String?>.subscript")]
    public void OtherUseOfANullableIndexerOrElement_IsAnErrorAtTheBracket(string statement, string position, string member)
        => AssertDiagnostics(
            WithLibrary,
            $"func F(person: Person) {{\n{statement}\n}}\nfunc Parts() = Person().Parts()\nfunc Main() {{ }}",
            Unsupported(position, member));

    [Fact]
    public Task ArrayWithoutNulls_IsUsed() => AssertBodyRunsAsync("""
        let person = Person()
        Print(person["key"].Length)
        Print(person.Rows()[0].Length)
        person.Names = "a b".Split(' ')
        person.Titles = person.Names
        Print(Person.CountAll(person.Titles))
        """, "3\n2\n2\n");

    // Rule 10.1.4.
    [Fact]
    public Task ArrayWithoutNulls_IsAnArgumentForOneThatMayHoldThem() => AssertBodyRunsAsync("""
        let words = "a b".Split(' ')
        Print(Person.Count(words))
        Print(Person.Count(values: words))
        Print(Person.Choose(words))
        let person = Person(words)
        Print(person.Nicknames.Length)
        Print(person[words])
        Print(Person.CountRows(Arrays.Nested()))
        Print(Person.Count(true ? words : person.Parts()))
        Print(Person.Choose(true ? words : person.Parts()))
        """, "2\n2\narray\n2\n2\n2\n2\narray\n");

    [Fact]
    public void ArrayWithoutNulls_IsNotOneThatMayHoldThemElsewhere() => AssertErrors("""
        let words = "a b".Split(' ')
        let person = Person()
        var parts = person.Parts()
        parts = words
        person.Nicknames = words
        person.Aliases = words
        person.Rows()[0] = words
        let either = true ? words : parts
        """,
        "SILK2009 5:9: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2009 6:20: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2009 7:18: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2009 8:20: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2034 9:19: The branches of '? :' have incompatible types 'Array<String>' and 'Array<String?>'");

    [Fact]
    public void ArraysWithoutACommonType_AreNamedInTheError() => AssertErrors(
        "let x = when { true -> Person().Parts(); false -> (true ? Legacy.Items() : \"a b\".Split(' ')); else -> \"a\" }",
        "SILK2034 2:9: The branches of 'when' have incompatible types 'Array<String?>' and 'Array<String>'");

    [Fact]
    public void ArrayThatMayHoldNulls_IsNotOneWithoutThem() => AssertErrors("""
        var words = "a b".Split(' ')
        words = Person().Parts()
        Person.CountAll(Person().Parts())
        Arrays.Nested()[0] = Person().Parts()
        Person().Names = Person().Parts()
        """,
        "SILK2009 3:9: Cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2007 4:17: Argument for parameter 'values' of 'Person.CountAll': cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2009 5:22: Cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2009 6:18: Cannot convert type 'Array<String?>' to 'Array<String>'");

    [Fact]
    public void BranchOfAnArgument_ThatDoesNotFit_IsReportedWithTheTypeOfTheParameter() => AssertErrors("""
        let words = "a b".Split(' ')
        Person.Count(true ? words : 5)
        Person(if true { 5 } else { words })
        Person(when { true -> words; else -> 5 })
        Person.CountRows(true ? Person().Rows() : Person().Pages())
        """,
        "SILK2009 3:29: Cannot convert type 'Int' to 'Array<String?>'",
        "SILK2009 4:18: Cannot convert type 'Int' to 'Array<String?>'",
        "SILK2009 5:38: Cannot convert type 'Int' to 'Array<String?>'",
        "SILK2009 6:43: Cannot convert type 'Array<Array<String>?>' to 'Array<Array<String?>>'");

    // Rule 7.16.1.
    [Fact]
    public Task ArrayThatSaysNothingAboutNull_ConvertsBothWays() => AssertBodyRunsAsync("""
        let person = Person()
        let words = "a b c".Split(' ')
        let legacy = Legacy()
        legacy.Names = person.Parts()
        legacy.Titles = person.Parts()
        legacy["key"] = person.Parts()
        Legacy.Rows()[0] = person.Parts()
        Print("${legacy.Names.Length} ${legacy.Titles.Length} ${Legacy.Count(person.Parts())}")
        legacy.Names = words
        legacy.Titles = words
        legacy["key"] = words
        Legacy.Rows()[0] = words
        Print("${legacy.Names.Length} ${legacy.Titles.Length} ${Legacy.Count(words)}")
        person.Names = legacy.Names
        person.Nicknames = legacy.Names
        Print(Person.CountAll(legacy["key"]))
        Print(Legacy.Items()[0])
        Print(Legacy.IsNull(Legacy.Items()[1]))
        Print(Legacy.IsNull(Legacy()[0]))
        """, "2 2 2\n3 3 3\n3\na\ntrue\ntrue\n");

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
        Print(person.Country.Length)
        Print(person.Score)
        Print(person.Self().Title)
        Print(person.Parts().Length)
        """, "3\n3\n2\n7\nDr\n2\n");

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
    public Task NullableValueType_IsUsedLikeOneOfTheProgram() => AssertRunsAsync("""
        struct Box(let Value: Any?)
        class Knob : Dial() { override func Turn(steps: Int?): String = "Knob, " + super.Turn(steps) }
        class Numbered(override let Number: Int?) : Demanding.INullableValue
        func Show(value: Demanding.INullableValue) { Print(Box(value.Number)) }

        func Main() {
            let n: Int? = 7
            Print("${Library.TakesNullable(1)} ${Library.TakesNullable(n)} ${Library.TakesNullable(null)}")

            let person = Person()
            Print(Box(person.Height))
            person.Height = 180
            person.Birthday = .Sunday
            Print(Box(person.Height))
            Print(Box(person.Birthday))
            person.Height = null
            Print(Box(person.Height))
            person.Marks[1] = person.Marks[0]
            person.Marks[0] = null
            Print(Box(person.Marks[0]))
            Print(Box(person.Marks[1]))

            var found: Int? = 1
            ByReference.FindNullable(&found)
            Print(Box(found))
            Print("${Person.Weigh(n)} ${Person.Weigh(3)} ${Person.Weigh(null)}")

            Print("${Person.Rate(n)}, ${Person.Rate("good")}, ${Person.Pair(null, "b")}")
            Print("${Person.Grade(1)}, ${Person.Grade(n)}, ${Person.Grade("a")}, ${Person.Grade(0.5)}")
            Print(Person.Measure())
            Print(Person.Measure(size: 7, count: n, price: null, line: 3))
            let dial: Dial = Knob()
            Print("${dial.Turn(2)}; ${dial.Turn(null)}")
            Show(Numbered(4))
            Show(Numbered(null))
        }
        """,
        """
        1 7 0
        Box(Value=null)
        Box(Value=180)
        Box(Value=Sunday)
        Box(Value=null)
        Box(Value=null)
        Box(Value=1)
        Box(Value=null)
        7 3 none
        7 points, good,  b
        long? 1, long? 7, object a, object 0.5
        none 5 Friday 1.5 30
        7 7 Friday  3
        Knob, Dial.Turn 2; Knob, Dial.Turn 0
        Box(Value=4)
        Box(Value=null)

        """, WithLibrary);

    /// <summary>
    /// The parameters of an override are those of the .NET method, also where they choose the overload (rule 4.17.2).
    /// </summary>
    [Fact]
    public Task OverloadWithANullableNumber_IsChosenBesideAnOverrideWithAny() => AssertRunsAsync("""
        class One() : Assessor() {
            override func Mark(value: Any): String = "One $value"
            func Unqualified(): String = Mark(1)
        }
        class Both() : Assessor() {
            override func Mark(value: Any): String = "Both $value"
            override func Mark(value: Int?): String = "Both, Int?"
        }
        interface Extending : IAssessor { override func Mark(value: Any): String { return "Extending $value" } }
        class Extended : Extending
        interface Declaring { func Mark(value: Any): String }
        interface Several : Declaring, IAssessor
        class OfSeveral : Several {
            override func Mark(value: Any): String = "Several $value"
            func OnSuper(): String = super.Mark(2)
        }
        func Show(assessor: Extending) { Print("${assessor.Mark(1)}, ${assessor.Mark("a")}") }

        func Main() {
            Print("${One().Mark(1)}, ${One().Unqualified()}, ${One().Mark("a")}")
            Print("${Both().Mark(1)}, ${Both().Mark("a")}")
            Show(Extended())
            let several: Several = OfSeveral()
            Print("${several.Mark(1)}, ${several.Mark("a")}, ${OfSeveral().OnSuper()}")
        }
        """,
        """
        int? 1, int? 1, One a
        Both, Int?, Both a
        default int? 1, Extending a
        default int? 1, Several a, default int? 2

        """, WithLibrary);

    [Fact]
    public void NullForAMember_IsNotYetSupported() => AssertErrors("""
        Person.LengthOf(null)
        Person().Nickname = null
        Person.Rate(null)
        """,
        "SILK2015 2:17: Giving a .NET member a value that may be null is not yet supported by the compiler",
        "SILK2015 3:21: Giving a .NET member a value that may be null is not yet supported by the compiler",
        "SILK2015 4:13: Giving a .NET member a value that may be null is not yet supported by the compiler");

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
