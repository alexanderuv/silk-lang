using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// .NET members that say whether they may be null, and those that say nothing.
/// </summary>
public sealed class NullabilityTests
{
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

    /// <summary>
    /// The error for a conversion that never fits names the type of each member (rule 10.1).
    /// </summary>
    [Theory]
    [InlineData("person.Find(\"a\")", "Person?")]
    [InlineData("Person.Current", "Person?")]
    [InlineData("person.Nickname", "String?")]
    [InlineData("person.Alias", "String?")]
    [InlineData("person.Title", "String")]
    [InlineData("person.Name", "String")]
    [InlineData("person.Height", "Int?")]
    [InlineData("person.Age", "Int")]
    [InlineData("Person.Species", "String?")]
    [InlineData("person.Lines()", "Array<String>?")]
    [InlineData("person.Parts()", "Array<String?>")]
    [InlineData("Console.ReadLine()", "String?")]
    [InlineData("\"a\".ToUpper()", "String")]
    // An attribute says that the type is not enough.
    [InlineData("person.Email", "String?")]
    [InlineData("person.Motto", "String?")]
    [InlineData("person.Friend()", "Person?")]
    [InlineData("person.Phone", "String")]
    [InlineData("person.Country", "String")]
    [InlineData("person.Self()", "Person")]
    // Only this member of its class says something.
    [InlineData("Legacy.Marked()", "String?")]
    [InlineData("Legacy.Inner.Maybe()", "String?")]
    // The others may be null, except a constant that is not (rule 7.16).
    [InlineData("Legacy.Something()", "String?")]
    [InlineData("Legacy().Field", "String?")]
    [InlineData("Legacy().Next", "Legacy?")]
    [InlineData("Legacy()[0]", "String?")]
    [InlineData("Legacy.Items()", "Array<String?>?")]
    [InlineData("Legacy.Items()!![0]", "String?")]
    [InlineData("Legacy.Greeting", "String")]
    [InlineData("Legacy.Blank", "String?")]
    // An indexer, and an element.
    [InlineData("person[0]", "String?")]
    [InlineData("person[true]", "String?")]
    [InlineData("person[\"a\"]", "String")]
    [InlineData("person.Parts()[0]", "String?")]
    [InlineData("person.Nicknames[0]", "String?")]
    [InlineData("person.Aliases[0]", "String?")]
    [InlineData("person.Names[0]", "String")]
    [InlineData("person.Rows()[0]", "Array<String?>")]
    [InlineData("person.Rows()[0][0]", "String?")]
    [InlineData("person.Pages()[0]", "Array<String>?")]
    [InlineData("Parts()[0]", "String?")]
    [InlineData("(true ? Legacy.Items()!! : person.Parts())[0]", "String?")]
    public void Member_HasTheTypeThatItsAnnotationsSay(string value, string type)
        => AssertDiagnostics(
            WithLibrary,
            $"func F(person: Person) {{\nlet x: Bool = {value}\n}}\nfunc Parts() = Person().Parts()\nfunc Main() {{ }}",
            $"SILK2009 2:15: Cannot convert type '{type}' to 'Bool'");

    [Theory]
    [InlineData("let x: Person = person.Find(\"a\")", "SILK2009 2:17: Cannot convert type 'Person?' to 'Person'")]
    [InlineData("let x: Any = person.Nickname", "SILK2009 2:14: Cannot convert type 'String?' to 'Any'")]
    [InlineData("person.Title = person.Nickname", "SILK2009 2:16: Cannot convert type 'String?' to 'String'")]
    [InlineData("person.Title = null", "SILK2353 2:16: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData("let x = person.Find(\"a\"); person.Title = x?.Title", "SILK2009 2:42: Cannot convert type 'String?' to 'String'")]
    [InlineData("person.Nickname += \"a\"", "SILK2020 2:17: Operator '+=' cannot be applied to operands of type 'String?' and 'String'")]
    [InlineData("person[0] += \"a\"", "SILK2020 2:11: Operator '+=' cannot be applied to operands of type 'String?' and 'String'")]
    [InlineData("person.Parts()[0] = 1", "SILK2009 2:21: Cannot convert type 'Int' to 'String?'")]
    [InlineData("person.Names[0] = person[0]", "SILK2009 2:19: Cannot convert type 'String?' to 'String'")]
    public void NullableValue_IsNotUsedAsOneThatIsNot(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func F(person: Person) {{\n{statement}\n}}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("person.Find(\"a\").Name", "2:18", "Name", "Person?")]
    [InlineData("Person.Current.Name = \"a\"", "2:16", "Name", "Person?")]
    [InlineData("Person.Current.Find(\"a\")", "2:16", "Find", "Person?")]
    [InlineData("person[0].Length", "2:11", "Length", "String?")]
    [InlineData("person.Parts()[0].Length", "2:19", "Length", "String?")]
    [InlineData("person.Lines().Length", "2:16", "Length", "Array<String>?")]
    [InlineData("let parts = person.Parts(); Print(parts[0].Length)", "2:44", "Length", "String?")]
    public void MemberOfANullableValue_IsAnError(string statement, string position, string member, string type)
        => AssertDiagnostics(
            WithLibrary,
            $"func F(person: Person) {{\n{statement}\n}}\nfunc Main() {{ }}",
            $"SILK2351 {position}: Cannot use '{member}' on a value of type '{type}' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy");

    [Fact]
    public Task NullableValue_IsUsedLikeOneOfTheProgram() => AssertRunsAsync("""
        func Show(text: String?): String = "<$text ${text?.Length}>"
        func Inferred() = Person().Nickname
        func Main() {
            let person = Person()
            Print("${person.Nickname} ${person.Nickname == null} ${Inferred() == "a"}")
            person.Nickname = "Countess"
            let nickname: String? = person.Nickname
            Print("$nickname ${person.Nickname == "Countess"} ${Show(person.Nickname)} ${Show(person.Email)}")
            person.Nickname = person.Alias
            Print("${person.Nickname} ${Show(person[0])} ${Show(person[1])}")
            Print("${Person.Current?.Name} ${person.Find("Ada")?.Find("Bob")?.Name}")
            Print("a" + person.Nickname + Person.Species)
            person.Parts()[0] = null
            Print("${Show(person.Parts()[0])} ${Show(person.Parts()[1])}")
            Print("${person.Lines()?.Length} ${person.Pages()[0]?.Length} ${person.Pages()[1]?.Length}")
            person.Nickname = null
            person.Alias = null
            Print("${person.Nickname}")
        }
        """, """
        null true false
        Countess true <Countess 8> <null null>
        null <first 5> <null null>
        find Ada
        find Bob
        null null
        anullhuman
        <a 1> <null null>
        null 1 null
        null

        """, WithLibrary);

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
        person.Rows()[0] = words
        let either = true ? words : parts
        """,
        "SILK2009 5:9: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2009 6:20: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2034 7:19: The branches of '? :' have incompatible types 'Array<String>' and 'Array<String?>'");

    [Fact]
    public void ArraysWithoutACommonType_AreNamedInTheError() => AssertErrors(
        "let x = when { true -> Person().Parts(); false -> \"a b\".Split(' '); else -> \"a\" }",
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

    /// <summary>
    /// The elements of an array without annotations may be null. As an argument, it takes an array without nulls, too (rule 10.1.4).
    /// </summary>
    [Fact]
    public Task ArrayThatSaysNothingAboutNull_MayHoldNulls() => AssertBodyRunsAsync("""
        let person = Person()
        let legacy = Legacy()
        legacy.Names = person.Parts()
        legacy.Titles = person.Parts()
        legacy["key"] = person.Parts()
        Legacy.Rows()!![0] = person.Parts()
        person.Nicknames = legacy.Names!!
        Print("${legacy.Names?.Length} ${legacy.Titles!!.Length} ${Legacy.Count(person.Parts())} ${Legacy.Count("a b c".Split(' '))}")
        legacy["key"] = null
        Print("${legacy.Names?.Length} ${Legacy.Items()?[0]} ${Legacy.Items()?[1]}")
        """, "2 2 2 3\nnull a null\n");

    [Fact]
    public void NullableValue_IsNotReturnedOrADefaultWhereNullIsNotAllowed() => AssertDiagnostics(WithLibrary, """
        func Block(): String {
            return Console.ReadLine()
        }
        func Expression(): String = Console.ReadLine()
        func Inferred() = Console.ReadLine()
        func Default(text: String = Console.ReadLine()) { }
        func Main() {
            let text: String = Inferred()
        }
        """,
        "SILK2009 2:12: Cannot convert type 'String?' to 'String'",
        "SILK2009 4:29: Cannot convert type 'String?' to 'String'",
        "SILK2051 6:29: Default value of parameter 'text' of 'Default': cannot convert type 'String?' to 'String'",
        "SILK2009 8:24: Cannot convert type 'String?' to 'String'");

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

    /// <summary>
    /// A parameter takes null if it says so (V8-74). An overload that does not is not one of those for null.
    /// </summary>
    [Fact]
    public Task Argument_MayBeNullWhereTheParameterSaysSo() => AssertBodyRunsAsync("""
        let none: String? = null
        let some: String? = "some"
        let n: Int? = 2
        let person = Person()
        Print("${Person.LengthOf(null)} ${Person.LengthOf(none)} ${Person.LengthOf(some)} ${Person.LengthOf(text: null)}")
        Print("${Person.Rate(n)}, ${Person.Rate(some)}, ${Person.Describe(null)}, ${Person.Describe(n)}, ${Person.Describe(some)}")
        Print("${Person.Greet()}, ${Person.Greet(greeting: null)}, ${Person.Greet(some, "Hi")}, ${Person.Greet("Ada")}")
        Print("${Person.Mix(n, 1)}, ${Person.Mix(1, n)}, ${Person.Mix(null, "a")}, ${Person.Blend(n, "a")}, ${Person.Blend(none, 1)}")
        Print("${Person.CountAny(null)} ${Person.CountAny(person.Parts())} ${Person.CountAny("a b c".Split(' '))} ${Person.CountAny(person.Lines())}")

        let values = System.Collections.Specialized.NameValueCollection()
        values[null] = "x"
        values["a"] = none
        Print("${values[null]} ${values["a"]}")

        var text: String? = "a"
        ByReference.Clear(&text)
        Print(text)
        var link: Uri?
        Print("${Uri.TryCreate("https://silk.example", UriKind.Absolute, &link)} ${link?.Host}")
        """, """
        -1 -1 4 -1
        2 points, some, null, Int32 2, String some
        Hello stranger, - stranger, Hi some, Hello Ada
        2 object 1, object 1 2,  object a, 2 object? a, object?  1
        none 2 3 none
        x null
        null
        true silk.example

        """);

    [Theory]
    [InlineData("Person.CountAll(person.Lines())", "SILK2007 2:17: Argument for parameter 'values' of 'Person.CountAll': cannot convert type 'Array<String>?' to 'Array<String>'")]
    [InlineData("Version(person.Nickname)", "SILK2007 2:9: Argument for parameter 'version' of 'Version': cannot convert type 'String?' to 'String'")]
    [InlineData("person.Find(null)", "SILK2353 2:13: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData("person.Find(name: person.Alias)", "SILK2007 2:19: Argument for parameter 'name' of 'Person.Find': cannot convert type 'String?' to 'String'")]
    [InlineData("person[person.Alias]", "SILK2055 2:7: No overload of 'Person.subscript' accepts these arguments")]
    [InlineData("\"a\".Contains(person.Alias)", "SILK2055 2:5: No overload of 'String.Contains' accepts these arguments")]
    [InlineData("\"a\".Contains(person.Alias ?? (true ? \"b\" : null))", "SILK2055 2:5: No overload of 'String.Contains' accepts these arguments")]
    // As in C#, 'null' fits both, and neither is more specific.
    [InlineData("Person.Rate(null)", "SILK2056 2:8: The call to 'Person.Rate' is ambiguous between 2 overloads")]
    [InlineData("Console.WriteLine(null)", "SILK2056 2:9: The call to 'Console.WriteLine' is ambiguous between 2 overloads")]
    [InlineData("let n: Int? = 1; Person.Blend(n, 1)", "SILK2056 2:25: The call to 'Person.Blend' is ambiguous between 2 overloads")]
    [InlineData("Person.Mix(1, 1)", "SILK2056 2:8: The call to 'Person.Mix' is ambiguous between 2 overloads")]
    // The parameters of both say nothing about null.
    [InlineData("Legacy.Pair(null)", "SILK2056 2:8: The call to 'Legacy.Pair' is ambiguous between 2 overloads")]
    public void Argument_ThatDoesNotFitWhatTheParameterSaysAboutNull_IsAnError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func F(person: Person) {{\n{statement}\n}}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// The constructor of a .NET base class takes null like any other method.
    /// </summary>
    [Fact]
    public Task BaseConstructor_TakesNull() => AssertRunsAsync("""
        class Failure(text: String?) : Exception(text) {
            override var Source: String? = null
        }
        class Wrapped : Exception {
            init(cause: Exception?) : super(null, cause) { }
        }
        func Main() {
            Print("${Failure("a").Message} ${Failure(null).InnerException == null} ${Failure("a").Source}")
            Print("${Wrapped(null).InnerException == null} ${Wrapped(Failure("b")).InnerException?.Message}")
        }
        """, """
        a true null
        true b

        """, WithLibrary);

    /// <summary>
    /// A member that takes or gives null is overridden and implemented with the types it has. One that gives none fits a .NET
    /// member that may (rule 10.1.3).
    /// </summary>
    [Fact]
    public Task MemberWithNullableTypes_IsOverriddenAndImplemented() => AssertRunsAsync("""
        class Simple() : Intricate() {
            override func Quote(text: String?): String = "'$text' " + super.Quote(text)
            override let Nick: String? = null
        }
        class Named() : Intricate() { override let Nick: String = "named" }
        class Greeter : IGreeter {
            override let Target: String = "t"
            override let Nick = "nick"
            override func Quote(text: String?): String = "($text)"
        }
        struct Reversed : System.Collections.IComparer {
            override func Compare(x: Any?, y: Any?): Int = "$y".CompareTo("$x")
        }
        interface Nicked { let Nick: String?; func Quote(text: String?): String }
        class Inheriting : Intricate(), Nicked, Demanding.INullable
        class Repeating : Annotating() { override func Repeat(text: String?): String = "$text " + super.Repeat(text) }
        class Echoing : Unsaying() { override func Repeat(text: String?): String = "echo $text" }
        class Labeler : HalfLabeling() { override func Label(text: String?, suffix: String?): String = "<" + super.Label(text, suffix) + ">" }
        struct Money(let Amount: Int) : IFormattable {
            override func ToString(format: String?, provider: IFormatProvider?): String = "$Amount coins ($format)"
        }
        interface Quoting : Demanding.INullable { override func Quote(text: String?): String { return "default $text" } }
        class Quoter : Quoting
        func Main() {
            let simple: Intricate = Simple()
            Print("${simple.Quote(null)} ${simple.Quote("a")} ${simple.Nick}")
            Print("${(Named() as Intricate).Nick} ${Named().Nick.Length}")
            let greeter: IGreeter = Greeter()
            Print("${greeter.Quote(null)} ${greeter.Nick} ${Clients.NickOf(greeter)} ${Greeter().Nick.Length}")
            let items = System.Collections.ArrayList()
            items.Add("a")
            items.Add(null)
            items.Add("z")
            items.Sort(Reversed())
            Print("${items[0]} ${items[1]} ${items[2]}")
            Print((Quoter() as Demanding.INullable).Quote(null))
            Print((Repeating() as Annotating).Repeat(null))
            Print("${(Echoing() as Annotating).Repeat(null)} ${Echoing().Repeat(null)}")
            Print("${(Labeler() as Labeling).Label(null, "a")} ${Labeler().Label(null, null)}")
            Print("${(Inheriting() as Nicked).Nick} ${(Inheriting() as Nicked).Quote(null)} ${(Inheriting() as Demanding.INullable).Quote("a")}")
            Print("${Money(3)} ${String.Format("{0:x}", Money(4))}")
        }
        """, """
        'null' <> 'a' <a> null
        named 5
        (null) nick nick 4
        z null a
        default null
        null nothing
        echo null echo null
        <a> <none>
        null <> <a>
        3 coins (null) 4 coins (x)

        """, WithLibrary);

    private const string OnlyInNull = "is already declared; overloads cannot differ only in whether a reference type is nullable";

    /// <summary>
    /// .NET would take a method for the one that is given null, and a caller could give it null.
    /// </summary>
    [Theory]
    [InlineData("class C : Intricate() { override func Quote(text: String): String = text }",
        "SILK2125 2:39: 'Quote(String)' overrides nothing; 'Intricate' declares 'Quote(String?)'")]
    [InlineData("class C : Intricate() { func Quote(text: String): String = text }",
        $"SILK2363 2:30: Function 'Intricate.Quote' {OnlyInNull}")]
    [InlineData("class C : Rejecting() { func Repeat(text: String?): String = \"$text\" }", $"SILK2363 2:30: Function 'Rejecting.Repeat' {OnlyInNull}")]
    [InlineData("class C : Unsaying() { func Repeat(text: String): String = text }", $"SILK2363 2:29: Function 'Unsaying.Repeat' {OnlyInNull}")]
    [InlineData("class C : Annotating() { override func Repeat(text: String): String = text }",
        "SILK2125 2:40: 'Repeat(String)' overrides nothing; 'Annotating' declares 'Repeat(String?)'")]
    [InlineData("class C : Unsaying() { override func Repeat(text: String): String = text }",
        "SILK2125 2:38: 'Repeat(String)' overrides nothing; 'Unsaying' declares 'Repeat(String?)'")]
    [InlineData("class C : HalfLabeling() { override func Label(text: String?, suffix: String): String = suffix }",
        "SILK2125 2:42: 'Label(String?, String)' overrides nothing; 'HalfLabeling' declares 'Label(String?, String?)'")]
    [InlineData("interface I { func Repeat(text: String): String? }; class C : Unsaying(), I",
        "SILK2198 2:59: 'C' does not implement 'I.Repeat(String): String?'")]
    [InlineData("class C : Rejecting() { override func Repeat(text: String?): String = \"$text\" }",
        "SILK2125 2:39: 'Repeat(String?)' overrides nothing; 'Rejecting' declares 'Repeat(String)'")]
    [InlineData("class C : Demanding.INullable { override func Quote(text: String): String = text }",
        "SILK2125 2:47: 'Quote(String)' overrides nothing; 'INullable' declares 'Quote(String?)'")]
    [InlineData("class C : Demanding.INullable { func Quote(text: String): String = text }",
        "SILK2198 2:7: 'C' does not implement 'INullable.Quote(String?): String'")]
    [InlineData("open class C : IGreeter { override let Target: String = \"\"; open func Quote(text: String): String = text }",
        $"SILK2363 2:71: Function 'IGreeter.Quote' {OnlyInNull}")]
    [InlineData("interface I { let Nick: String }; class C : Intricate(), I", "SILK2198 2:41: 'C' does not implement 'I.Nick: String'")]
    [InlineData("interface I { func Quote(text: String): String }; class C : Intricate(), I",
        "SILK2198 2:57: 'C' does not implement 'I.Quote(String): String'")]
    [InlineData("class C : Intricate() { override func Quote(text: String?): String? = text }",
        "SILK2126 2:61: 'Quote' returns 'String?', but 'Intricate.Quote' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    public void MemberThatDiffersInWhatIsNullable_IsReported(string declaration, string expected)
        => AssertDiagnostics(WithLibrary, $"import System\n{declaration}\nfunc Main() {{ }}", expected);

    /// <summary>A member that may be null implements a .NET one of a less specific type that may be null (rule 4.9.1).</summary>
    [Fact]
    public Task MemberThatMayBeNull_ImplementsOneOfALessSpecificType() => AssertRunsAsync("""
        class Riddle : IPuzzle, IAnswer {
            override let Clue: String? = "clue"
            override func Solve() = Environment.GetEnvironmentVariable("SILK_IS_NOT_SET")
        }
        struct Short : IAnswer { override func Solve(): String? = "short" }
        interface INamed : IAnswer { override func Solve(): String? }
        class Named : INamed { override func Solve(): String? = "named" }
        open class Answering { open func Solve(): String? = "inherited" }
        class Inheriting : Answering(), IAnswer
        class OfGeneric : SolvedByOne(), IAnswer
        func Main() {
            let riddle = Riddle()
            Print("${(riddle as IPuzzle).Clue} ${(riddle as IPuzzle).Solve()} ${(riddle as IAnswer).Solve()}")
            Print("${(Short() as IAnswer).Solve()} ${(Named() as IAnswer).Solve()} ${(Inheriting() as IAnswer).Solve()}")
            Print((OfGeneric() as IAnswer).Solve())
        }
        """, """
        clue null null
        short named inherited
        solved by one

        """, WithLibrary);

    /// <summary>
    /// What a .NET class runs for its interface may be null, although it has a member that is not. A Silk interface that
    /// promises more is not implemented then (rule 4.10.3).
    /// </summary>
    [Fact]
    public async Task MemberThatIsNeverNull_IsNotImplementedByOneThatRunsForItAndMayBe()
    {
        const string Sure = "interface ISure : IPuzzle { override func Solve(): String }\n";
        AssertDiagnostics(
            WithLibrary,
            Sure + "class C : Unsolved(), ISure; func Main() { }",
            "SILK2198 2:7: 'C' does not implement 'ISure.Solve(): String'");
        await AssertRunsAsync(Sure + """
            class A : Unsolved(), ISure { override func Solve(): String = "own" }
            class B : Solved(), ISure
            func Main() { Print("${(A() as ISure).Solve()} ${(A() as IPuzzle).Solve()} ${(B() as ISure).Solve().Length}") }
            """, "own own 6\n", WithLibrary);
    }

    /// <summary>
    /// A C# class does not implement a member whose array says something else about null in its elements (rules 4.10.3 and
    /// 10.1.4), also where .NET would take it.
    /// </summary>
    [Theory]
    [InlineData("class C : GappedManifest(), IManifest",
        "SILK2198 2:7: 'C' does not implement 'IManifest.Items(): Array<String>', 'IManifest.Rows(): Array<Array<String>>' and 'IManifest.Tags: Array<String>'",
        "SILK2225 2:29: 'C' cannot inherit both 'GappedManifest.Labels' and 'IManifest.Labels' because no return type fits both")]
    // The caller of the interface could store null in the array.
    [InlineData("class C : FullManifest(), IGappedManifest",
        "SILK2198 2:7: 'C' does not implement 'IGappedManifest.Items(): Array<String?>', 'IGappedManifest.Rows(): Array<Array<String?>>' and 'IGappedManifest.Tags: Array<String?>'",
        "SILK2225 2:27: 'C' cannot inherit both 'FullManifest.Labels' and 'IGappedManifest.Labels' because no return type fits both")]
    [InlineData("class C : FilledItemList(), IGappedManifest", "SILK2198 2:7: 'C' does not implement 'IGappedManifest.Items(): Array<String?>'")]
    [InlineData("abstract class B : GappedManifest(), IItemList; class C : B()", "SILK2198 2:55: 'C' does not implement 'IItemList.Items(): Array<String>'")]
    // Without annotations, the array and its elements may be null.
    [InlineData("class C : UnmarkedManifest(), IManifest",
        "SILK2198 2:7: 'C' does not implement 'IManifest.Items(): Array<String>', 'IManifest.Rows(): Array<Array<String>>' and 'IManifest.Tags: Array<String>'",
        "SILK2225 2:31: 'C' cannot inherit both 'UnmarkedManifest.Labels' and 'IManifest.Labels' because no return type fits both")]
    [InlineData("class C : FullManifest(), IUnmarkedManifest",
        "SILK2198 2:7: 'C' does not implement 'IUnmarkedManifest.Items(): Array<String?>?', 'IUnmarkedManifest.Rows(): Array<Array<String?>?>?' and 'IUnmarkedManifest.Tags: Array<String?>?'",
        "SILK2225 2:27: 'C' cannot inherit both 'FullManifest.Labels' and 'IUnmarkedManifest.Labels' because no return type fits both")]
    // The C# class has the interface, but not the one that promises the same.
    [InlineData("interface I : IItemList { override func Items() = \"a\".Split(' ') }; class C : ItemList(), I",
        "SILK2198 2:75: 'C' does not implement 'I.Items(): Array<String>'")]
    // A property that is only assigned.
    [InlineData("class C : FullManifest(), IGappedLabelled",
        "SILK2225 2:27: 'C' cannot inherit both 'FullManifest.Labels' and 'IGappedLabelled.Labels' because no return type fits both")]
    [InlineData("class C : GappedManifest(), ILabelled",
        "SILK2225 2:29: 'C' cannot inherit both 'GappedManifest.Labels' and 'ILabelled.Labels' because no return type fits both")]
    [InlineData("class C : TextItems(), IItemList", "SILK2068 2:24: 'ItemsOf.Items' needs generic types, which is not yet supported by the compiler")]
    public void ArrayOfAMember_WithOtherNullsThanTheInterface_IsReported(string declaration, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"import System\n{declaration}\nfunc Main() {{ }}", expected);

    /// <summary>An abstract class of a library leaves such a member to its subclasses, too.</summary>
    [Fact]
    public async Task ArrayOfAMember_WithOtherNullsThanTheInterface_IsLeftOutByAnAbstractClass()
    {
        using var library = new SilkLibrary("Lib", "import System; public abstract class B : GappedManifest(), IItemList; func Main() { }", WithLibrary);
        AssertDiagnostics(library.Options, "class C : B(); func Main() { }", "SILK2198 1:7: 'C' does not implement 'IItemList.Items(): Array<String>'");
        await AssertRunsAsync("""
            import System
            class C : B(), IItemList { override func IItemList.Items() = "own".Split(' ') }
            func Main() { Print("${(C() as IItemList).Items()[0]} ${C().Items()[0]}") }
            """, "own null\n", library.Options);
    }

    /// <summary>
    /// The same arrays implement each other. A C# class also implements the interfaces that it lists itself.
    /// </summary>
    [Fact]
    public Task ArrayOfAMember_WithTheNullsOfTheInterface_ImplementsIt() => AssertRunsAsync("""
        class Full : FullManifest(), IManifest
        class Gapped : GappedManifest(), IGappedManifest
        class Unmarked : UnmarkedManifest(), IUnmarkedManifest
        class Listed : ItemList(), IItemList
        class Filled : FilledItemList(), IItemList
        class Numbers : NumberItems(), INumberList
        class Labelled : FullManifest(), ILabelled
        class Own : GappedManifest(), IItemList { override func IItemList.Items() = "own".Split(' ') }
        func Show(m: IManifest) {
            m.Labels = "a b".Split(' ')
            Print("${m.Items()[0]} ${m.Rows()[0][0]} ${m.Tags[0]} ${m.Labels[1]}")
        }
        func ShowGapped(m: IGappedManifest) = Print("${m.Items()[0]} ${m.Rows()[0][0]} ${m.Tags[0]} ${m.Labels[0]}")
        func ShowUnmarked(m: IUnmarkedManifest) = Print("${m.Items()?[0]} ${m.Tags?.Length}")
        func Main() {
            Show(Full())
            ShowGapped(Gapped())
            ShowUnmarked(Unmarked())
            Print("${(Listed() as IItemList).Items().Length} ${(Filled() as IItemList).Items()[0]}")
            let labelled = Labelled()
            (labelled as ILabelled).Labels = "c d".Split(' ')
            Print(labelled.Labels[1])
            Print("${(Numbers() as INumberList).Items()[0]} ${(Own() as IItemList).Items()[0]}")
        }
        """, """
        full full row full tag b
        null null null null
        unmarked 1
        1 filled
        d
        0 own

        """, WithLibrary);

    /// <summary>
    /// A member with exactly the type of the interface member implements it where another hides it (rule 4.10.3), although .NET,
    /// for which the two arrays have the same type, would run the other.
    /// </summary>
    [Fact]
    public Task ArrayOfAMember_ThatAnotherHides_ImplementsTheInterfaceWithItsNulls() => AssertRunsAsync("""
        interface IFull { func Items() = "default".Split(' ') }
        class Full : HidingManifest(), IManifest, IFull
        class Gapped : HidingManifest(), IGappedManifest
        func Main() {
            let full = Full() as IManifest
            full.Labels = "a b".Split(' ')
            Print("${full.Items()[0]} ${full.Rows()[0][0]} ${full.Tags[0]} ${full.Labels[1]} ${(full as IFull).Items()[0]}")
            let gapped = Gapped() as IGappedManifest
            Print("${gapped.Items()[0]} ${gapped.Rows()[0][0]} ${gapped.Tags[0]} ${gapped.Labels[0]} ${Full().Items()[0]}")
        }
        """, """
        full full row full tag b full
        null null null null null

        """, WithLibrary);

    /// <summary>
    /// A subclass keeps what its base class implements the interface with (rule 4.10.3) if it overrides the hiding member, which
    /// .NET would take for the implementation, too. Only a class that lists the interface again must fit it.
    /// </summary>
    [Fact]
    public async Task ArrayOfAMember_ThatAnotherHides_IsKeptBelowAnOverrideOfThat()
    {
        const string Base = "public open class Base : HidingManifest(), IManifest";
        const string Program = """
            class C : Base() {
                override func Items() = GappedManifest().Items()
                override let Tags = GappedManifest().Tags
            }
            func Main() {
                let full = C() as IManifest
                Print("${full.Items()[0]} ${full.Tags[0]} ${C().Items()[0]} ${C().Tags[0]}")
            }
            """;
        const string Output = "full full tag null null\n";
        await AssertRunsAsync($"{Base}\n{Program}", Output, WithLibrary);
        using var library = new SilkLibrary("Lib", $"import System; {Base}; func Main() {{ }}", WithLibrary);
        await AssertRunsAsync($"import System\n{Program}", Output, library.Options);
        AssertDiagnostics(
            WithLibrary,
            $"{Base}\nclass C : Base(), IManifest {{ override func Items() = GappedManifest().Items() }}\nfunc Main() {{ }}",
            "SILK2126 2:45: 'Items' returns 'Array<String?>', but 'IManifest.Items' returns 'Array<String>'; an override returns the same type or a reference type that is a subtype of it");
    }

    /// <summary>
    /// What .NET says nothing about may be null, and everything that works on such a value works without a warning (rule 7.16).
    /// </summary>
    [Fact]
    public async Task MemberWithoutAnnotations_GivesAndTakesNull()
    {
        const string Source = """
            class Echo : Legacy() { override func Repeat(text: String?): String = text ?? "nothing" }
            func Find() = Legacy.Nothing()
            func Main() {
                Print("${Legacy.Nothing()?.Length} ${Legacy.Nothing()?[0]} ${Legacy.Nothing() ?? "a"} ${Legacy.Nothing() == null}")
                Print((1 > 2 ? "a" : Legacy.Nothing()) ?? "b")
                let text = Legacy.Something()
                if text != null { Print(text.Length) }
                Print(Legacy.Something()!!.Length)
                let legacy = Legacy()
                legacy.Field = null
                legacy.Next = null
                Print("${Legacy.IsNull(null)} ${Legacy.IsNull(legacy.Field)} ${Legacy.IsNull(Find())} ${Legacy.IsNull("a")}")
                let number: Int? = 1
                Print("${Legacy.Kind(true ? number : "a")} ${legacy.Repeat(null)} ${Echo().Repeat(null)}")
                var forgotten: String? = "text"
                ByReference.Forget(&forgotten)
                Print(forgotten)
                if Legacy.TryFind("a", &forgotten) { Print(forgotten) }
            }
            """;
        Assert.Empty(new Compilation(SourceText.From(Source), "program", WithLibrary).Compile(new InMemoryAssemblyOutput()));
        await AssertRunsAsync(Source, "null null a true\nb\n9\n9\ntrue true true false\nobject 1 null nothing\nnull\na\n", WithLibrary);
    }

    /// <summary>
    /// Tests and assertions prove types for such a value as for any other one that may be null (rule 7.12.2).
    /// </summary>
    [Fact]
    public Task ValueOfAMemberWithoutAnnotations_HasEveryTypeThatIsProvedForIt() => AssertRunsAsync("""
        interface Named { func Tag(): Int }
        open class Shape { let Side: Int = 2 }
        class Square : Shape(), Named { override func Tag(): Int = 1 }
        func Which(a: Any): String = "any"
        func Which(a: Named): String = "named"
        func Which(a: Shape): String = "shape"
        func Main() {
            let a = Legacy.Same(Square())
            if a is Shape && a is Named {
                let b = 1 < 2 ? a : null
                Print("${a.Side} ${a.Tag()} ${Which(a)} ${b?.Tag()}")
            }
            if a is Named? && a is Shape? { Print("${a?.Tag()} ${a?.Side} ${(a ?? Shape()).Side}") }
            a as Named
            a as Shape
            Print("${a.Side} ${a.Tag()}")
            when Legacy.Same(null) { is Shape -> Print("shape"); null -> Print("null"); else -> Print("else") }
            Print("${Legacy.Same(null) is Shape?} ${Legacy.Same(null) is Any}")
        }
        """, "2 1 named 1\n1 2 2\n2 1\nnull\ntrue false\n", WithLibrary);

    /// <summary>
    /// C# shows no <c>?</c> for such a member, so an error about its value names it, also after one <c>let</c>. One that says
    /// that it may be null has only the usual note (rule 7.16).
    /// </summary>
    [Theory]
    [InlineData("let text = Legacy.Something()\ntext.Trim()", "Legacy.Something", "3:12")]
    [InlineData("Legacy().Field.Trim()", "Legacy.Field", "3:1")]
    [InlineData("Legacy().Next.Repeat(\"a\")", "Legacy.Next", "3:1")]
    [InlineData("Legacy()[0].Trim()", "Legacy.subscript", "3:1")]
    [InlineData("LegacyDefaults.Current.Trim()", "LegacyDefaults.Current", "3:1")]
    [InlineData("let text = LegacyDefaults.Current; text.Trim()", "LegacyDefaults.Current", "3:12")]
    [InlineData("LegacySettings.Current.Trim()", "LegacyDefaults.Current", "3:1")]
    [InlineData("LegacySettings().Shown.Trim()", "LegacyDefaults.Shown", "3:1")]
    [InlineData("LegacyNumbers.Current.Trim()", "LegacyDefaults.Current", "3:1")]
    [InlineData("ILegacyDefaults.Common.Trim()", "ILegacyDefaults.Common", "3:1")]
    [InlineData("}\nclass C : LegacyDefaults() { func F() { Hidden.Trim() }", "LegacyDefaults.Hidden", "4:41")]
    [InlineData("}\nclass C : LegacyDefaults() { func F() { LegacyDefaults.Secret.Trim() }", "LegacyDefaults.Secret", "4:41")]
    [InlineData("}\nclass C : LegacyDefaults() { func F() { self[0].Trim() }", "LegacyDefaults.subscript", "4:41")]
    [InlineData("LegacyDefaults.Origin.Trim()", "LegacyDefaults.Origin", "3:1")]
    [InlineData("LegacyDefaults.get_Method().Trim()", "LegacyDefaults.get_Method", "3:1")]
    [InlineData("Legacy.Items()[0]", "Legacy.Items", "3:1")]
    [InlineData("let text: String = Legacy.Something()", "Legacy.Something", "3:20")]
    [InlineData("Print(Legacy.Something() + 1)", "Legacy.Something", "3:7")]
    [InlineData("Version(Legacy.Something())", "Legacy.Something", "3:9")]
    [InlineData("\"a\".Contains(Legacy.Something())", "Legacy.Something", "3:14")]
    [InlineData("let text = Legacy.Something()\n\"a\".Contains(text)", "Legacy.Something", "3:12")]
    [InlineData("let text = Legacy.Something()\n\"a\".Replace(text, text)", "Legacy.Something", "3:12")]
    [InlineData("let text = Legacy.Something()\ntext + text", "Legacy.Something", "3:12")]
    [InlineData("\"a\".Contains(true ? Legacy.Something() : \"b\")", "Legacy.Something", "3:21")]
    [InlineData("(true ? \"b\" : Legacy.Something()).Trim()", "Legacy.Something", "3:15")]
    [InlineData("let text = true ? Legacy.Something() : \"b\"\ntext.Trim()", "Legacy.Something", "3:19")]
    [InlineData("\"a\".Contains(Legacy().Next)", null, null)]
    [InlineData("\"a\".Replace(Legacy.Something(), 5)", null, null)]
    [InlineData("System.Text.StringBuilder(5, Legacy.Something())", null, null)]
    [InlineData("var number = 1; ByReference.Mixed(&number, \"a\", &Legacy().Field)", "Legacy.Field", "3:50")]
    [InlineData("var parts = \"a\".Split(' '); ByReference.Gather(&parts)", "ByReference.Gather", "3:49")]
    [InlineData("var number = 1; ByReference.Forget(&number)", null, null)]
    [InlineData("Person.CountAll(Legacy.Items())", "Legacy.Items", "3:17")]
    [InlineData("Person().Names = Legacy.Items()", "Legacy.Items", "3:18")]
    [InlineData("var text = \"a\"; ByReference.Forget(&text)", "ByReference.Forget", "3:37")]
    [InlineData("let text = Legacy.Something(); if text is IComparable? { text.Trim() }", "Legacy.Something", "3:12")]
    [InlineData("let text = Legacy.Something(); if text is IComparable || text == null { text.Trim() }", "Legacy.Something", "3:12")]
    [InlineData("let text = Legacy.Same(\"a\"); text as String?; let same = text; same.Trim()", "Legacy.Same", "3:12")]
    [InlineData("let text = Legacy.Same(\"a\"); text as String?; text as IComparable?; \"a\".Replace(text, text)", "Legacy.Same", "3:12")]
    [InlineData("let text = Legacy.Same(\"a\"); if text is IComparable? && text is ICloneable? { let same: IComparable = text }", "Legacy.Same", "3:12")]
    [InlineData("let number = Legacy.Same(1); if number is Int? { -number }", "Legacy.Same", "3:14")]
    [InlineData("let number = Legacy.Same(1); if number is Int? { Math.Max(number, 1) }", "Legacy.Same", "3:14")]
    [InlineData("let text = Legacy.Something(); if text != null { text.Foo() }", null, null)]
    [InlineData("let text = Legacy.Marked(); text.Trim()", null, null)]
    [InlineData("var text = Legacy.Something(); text.Trim()", null, null)]
    [InlineData("let text: String? = Legacy.Something(); text.Trim()", null, null)]
    public void ValueOfAMemberWithoutAnnotations_NamesTheMemberInTheError(string statement, string? member, string? position)
    {
        var text = SourceText.From($"import System\nfunc Main() {{\n{statement}\n}}");
        var error = Assert.Single(new Compilation(text, "program", WithLibrary).Compile(new InMemoryAssemblyOutput()), static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        var notes = error.Notes.Where(static note => note.Message.Contains("says nothing", StringComparison.Ordinal)).Select(note =>
        {
            var (line, column) = text.GetLineAndColumn(note.Span.Start);
            return $"{line}:{column}: {note.Message}";
        });
        Assert.Equal(member is null ? [] : [$"{position}: the .NET member '{member}' says nothing about null"], notes);
    }

    /// <summary>
    /// A <c>let</c> property without a written type is like a local one, wherever it is declared and used.
    /// </summary>
    [Theory]
    [InlineData("let Top = Legacy.Something()\nfunc F() { Print(Top.Length) }", "1:11")]
    [InlineData("func F() { Print(Top.Length) }\nlet Top = Legacy.Something()", "2:11")]
    [InlineData("class K { let P = Legacy.Something()\nfunc F() { Print(P.Length) } }", "1:19")]
    [InlineData("class K { let P = Legacy.Something()\nfunc F() { Print(self.P.Length) } }", "1:19")]
    [InlineData("class K { let P = Legacy.Something() }\nfunc F(k: K) { let s: String = k.P }", "1:19")]
    [InlineData("class K { let P = Legacy.Something() }\nfunc F(k: K) { let p = k.P; p.Trim() }", "1:19")]
    [InlineData("struct S { let P = Legacy.Something()\nfunc F() { P.Trim() } }", "1:20")]
    [InlineData("let Top = Legacy.Something()\nlet Other = Top\nfunc F() { Other.Trim() }", "1:11")]
    [InlineData("var Top = Legacy.Something()\nfunc F() { Top.Trim() }", null)]
    [InlineData("let Top: String? = Legacy.Something()\nfunc F() { Top.Trim() }", null)]
    [InlineData("class K { let P = Legacy.Something() get() = field }\nfunc F(k: K) { k.P.Trim() }", null)]
    public void LetPropertyWithTheValueOfAMemberWithoutAnnotations_NamesTheMember(string declarations, string? position)
    {
        var text = SourceText.From($"{declarations}\nfunc Main() {{ }}");
        var error = Assert.Single(new Compilation(text, "program", WithLibrary).Compile(new InMemoryAssemblyOutput()), static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        var notes = error.Notes.Where(static note => note.Message == "the .NET member 'Legacy.Something' says nothing about null").Select(note =>
        {
            var (line, column) = text.GetLineAndColumn(note.Span.Start);
            return $"{line}:{column}";
        });
        Assert.Equal(position is null ? [] : [position], notes);
    }

    /// <summary>
    /// Beside that note, a value that is not smart-cast has the one that says why (rule 7.15.2), and a copy of it can be checked.
    /// </summary>
    [Fact]
    public void TestedMemberWithoutAnnotations_HasBothNotes()
    {
        Assert.Equal(
            [
                "the .NET member 'Legacy.Field' says nothing about null",
                "'legacy.Field' is not smart-cast because 'Field' is declared in another assembly; copy it into a 'let' local and check the copy",
            ],
            Assert.Single(Compile("if legacy.Field != null { legacy.Field.Trim() }")).Notes.Select(static note => note.Message));
        Assert.Empty(Compile("let field = legacy.Field; if field != null { field.Trim() }"));

        static IEnumerable<Diagnostic> Compile(string statements)
            => new Compilation(SourceText.From($"func Main() {{ let legacy = Legacy(); {statements} }}"), "program", WithLibrary).Compile(new InMemoryAssemblyOutput());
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
    [InlineData("Nulls.Text().Trim()")]
    [InlineData("Nulls.Text().ToString()")]
    [InlineData("Print(Nulls.Text().Length)")]
    [InlineData("Fields().Next.Next = Fields()")]
    [InlineData("Print(Fields().Next.Spot.X)")]
    public async Task MemberOfANullReference_Throws(string statement)
    {
        var result = await RunAsync($"func Main() {{\nPrint(\"start\")\n{statement}\nPrint(\"end\")\n}}", options: WithLibrary);

        Assert.IsType<NullReferenceException>(result.Exception);
        Assert.Equal("start\n", result.Output);
    }

    /// <summary>
    /// .NET code can put a null where the type says that there is none. Nothing checks that when the value is read.
    /// </summary>
    [Fact]
    public Task NullThatDotNetPutsWhereTheTypeHasNone_IsRead() => AssertRunsAsync("""
        class Named(let Name: String)
        func Main() {
            let words = "a b".Split(' ')
            words.SetValue(null, 0)
            (words as System.Collections.IList)[1] = null
            Print("${words[0]} ${words[1]}")
            let named = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Named("a").GetType()) as Named
            Print(named.Name)
        }
        """, "null null\nnull\n");
}
