using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A type's name always means the type where it is in scope (rules 6.26.1 and 6.26.3): no local,
/// parameter, loop variable or top-level property can have it, and a property of a class or struct that
/// has it is used through <c>self</c>.
/// </summary>
public sealed class BinderTypeNameTests
{
    private const string Imports =
        "import System.IO.Path; import System.Text.StringBuilder as Text; import System.Threading; import System.Timers; import System.Collections.Generic";

    [Theory]
    [InlineData("func Main() { let $ = 1 }", 19)]
    [InlineData("func Main() { var $: Int = 1 }", 19)]
    [InlineData("func Main() { let $: Int }", 19)]
    [InlineData("func Main() { if true { let $ = 1 } }", 29)]
    [InlineData("func Main() { let $ = 1; Print($); Print($ + 1); Print($.Nope); $.Nope(); $ = 2; $ += 1; $++; if true { let y = $ } }", 19)]
    [InlineData("func Main() { for $ in 1...3 { Print($) } }", 19)]
    [InlineData("func F($: Int): Int = $ + 1\nfunc Main() { Print(F(1)); Print(F($: 2)) }", 8)]
    [InlineData("func F($: Int) = $.Nope\nfunc Main() { let x = F(1) }", 8)]
    [InlineData("func F(a: Int, $: Int = 1, b: Int = $) { }\nfunc Main() { F(1) }", 16)]
    [InlineData("class C { func F($: Int): Int = $ }\nfunc Main() { }", 18)]
    [InlineData("struct S { init($: Int) { Print($) } }\nfunc Main() { }", 17)]
    [InlineData("class C($: Int, y: Int = $) { let X: Int = $\n init { Print($) } }\nfunc Main() { C(1, 2) }", 9)]
    [InlineData("struct S($: Int) { let X = $ }\nfunc Main() { Print(S($: 1).X) }", 10)]
    [InlineData("class C { var X: Int = 1 set($) { field = $ } }\nfunc Main() { }", 30)]
    [InlineData("let $ = 1\nfunc Main() { Print($); Print($.Nope); let x: Int = $ }", 5)]
    [InlineData("var $: Int get() { return 1 } set(v) { }\nfunc Main() { $ = 1 }", 5)]
    public void LocalParameterLoopVariableOrTopLevelProperty_CannotHaveTheNameOfAType(string program, int column)
    {
        // One that is built in, an alias of it, one that the program declares, and imported ones: by name,
        // by an alias, of an imported namespace, and of System.
        foreach (var type in new[] { "String", "Int32", "Nothing", "Point", "Path", "Text", "Timer", "List", "DayOfWeek" })
        {
            AssertErrors(
                $$"""
                {{Imports}}
                {{program.Replace("$", type, StringComparison.Ordinal)}}
                struct Point(let X: Int)
                """,
                $"SILK2177 2:{column}: '{type}' is the name of a type");
        }
    }

    [Fact]
    public void NameOfATypeDeclaredTwice_IsReportedOnlyAsTheNameOfAType()
        => AssertErrors(
            """
            struct Point(let X: Int)
            let Point = 1
            let Point = 2
            func Point(text: String): Point = Point(1)
            func F(Int: Int, Int: Int) { }
            func Main() {
                let Point = 3
                let Point = 4
                Print(Point(5).X)
            }
            """,
            "SILK2177 2:5: 'Point' is the name of a type",
            "SILK2177 3:5: 'Point' is the name of a type",
            "SILK2177 5:18: 'Int' is the name of a type",
            "SILK2177 5:8: 'Int' is the name of a type",
            "SILK2177 7:9: 'Point' is the name of a type",
            "SILK2177 8:9: 'Point' is the name of a type");

    [Fact]
    public void NameOfANestedType_IsTakenOnlyInTheClassAroundIt()
        => AssertErrors(
            """
            let Inner = 1
            class Outer(
                Inner: Int, let X: Int = Inner) {
                class Inner { func F(Inner: Int) { } }
                func G() { let Inner = 1 }
                func H(): Int = Inner
            }
            func F(Inner: Int): Int { let y = Inner; return y }
            func Main() { let Inner = Inner; Print(Inner + F(Inner)) }
            """,
            "SILK2064 6:21: 'Inner' is a type and cannot be used as a value",
            "SILK2177 3:5: 'Inner' is the name of a type",
            "SILK2177 4:26: 'Inner' is the name of a type",
            "SILK2177 5:20: 'Inner' is the name of a type");

    [Theory]
    [InlineData("import Lib.Missing")]
    [InlineData("enum Missing { A }")]
    [InlineData("class Missing<T>")]
    public void NameOfATypeThatFailed_ReportsNothingMore(string type)
    {
        var (_, diagnostics, text) = Analyze($$"""
            {{type}}
            let Missing = 1
            class C(let Missing: Int, let Y: Int = Missing) {
                func F(Missing: Int): Int = Missing
                func G() { let Missing = 1; Print(Missing); Print(Missing.Nope) }
                func H(): Int = Missing + Missing.Nope
            }
            class D(let N: Int) {
                let Missing: Int
                init { Missing = N }
            }
            func Main() { Print(Missing) }
            """);

        Assert.Equal(1, text.GetLineAndColumn(Assert.Single(diagnostics).Span.Start).Line);
    }

    [Theory]
    [InlineData("Print(DayOfWeek)", 7)]
    [InlineData("Print(\"$DayOfWeek\")", 8)]
    [InlineData("let x: Int = DayOfWeek", 14)]
    [InlineData("DayOfWeek = 1", 1)]
    [InlineData("DayOfWeek += 1", 1)]
    [InlineData("DayOfWeek++", 1)]
    [InlineData("Int.TryParse(\"1\", &DayOfWeek)", 20)]
    [InlineData("DayOfWeek[0]", 1)]
    [InlineData("DayOfWeek?.ToString()", 1)]
    [InlineData("(DayOfWeek).ToString()", 2)]
    public void PropertyNamedLikeAType_UsedWithoutSelf_IsAnErrorThatNamesSelf(string statement, int column)
    {
        foreach (var program in ProgramsWithMember("var DayOfWeek: Int", statement))
            AssertErrors(program, $"SILK2178 4:{column}: 'DayOfWeek' is a type and cannot be used as a value; write 'self.DayOfWeek' for the property");
    }

    [Theory]
    [InlineData("var DayOfWeek: DayOfWeek", "Print(DayOfWeek.ToString())", 7, "ToString")]
    [InlineData("var Path: String", "Print(Path.Length)", 7, "Length")]
    [InlineData("var Path: String", "Path.Substring(1).Trim()", 1, "Substring")]
    [InlineData("var Random: Random", "Print(Random.Next(5))", 7, "Next")]
    [InlineData("var Point: Point", "Point.X = 1", 1, "X")]
    [InlineData("var Point: Point", "Point.X++", 1, "X")]
    [InlineData("var Point: Point", "Point.F()", 1, "F")]
    [InlineData("var Point: Point", "Int.TryParse(\"1\", &Point.X)", 20, "X")]
    public void MemberOfAPropertyNamedLikeAType_UsedWithoutSelf_IsAnErrorThatNamesSelf(string property, string statement, int column, string member)
    {
        var type = property.Split(' ', ':')[1];
        foreach (var program in ProgramsWithMember(property, statement))
        {
            AssertErrors(
                $"{program}\nstruct Point(var X: Int) {{ func F() {{ }} }}",
                $"SILK2179 4:{column}: The type '{type}' has no accessible static member named '{member}'; write 'self.{type}' for the property");
        }
    }

    [Theory]
    [InlineData("var DayOfWeek: Int", "Print(DayOfWeek.Monday)")]
    [InlineData("var Path: String", "Print(Path.Combine(\"a\", \"b\"))")]
    [InlineData("var Outer: Int", "Print(Outer.Inner(1).X)")]
    [InlineData("var Point: Int", "Print(Point(Point.ReferenceEquals(1, 2) ? 1 : 2).X)")]
    [InlineData("var Int: String", "Print(Int.Parse(\"1\") + Int.MaxValue)")]
    [InlineData("var Name: String", "Print(Name.Length)")]
    public void NameOfAType_BesideAPropertyOfThatName_LeadsToItsStaticMembers(string property, string statement)
    {
        foreach (var program in ProgramsWithMember(property, statement))
            AssertNoDiagnostics($"{program}\nstruct Point(let X: Int)\nclass Outer {{ class Inner(let X: Int) }}");
    }

    [Theory]
    [InlineData("DayOfWeek.Nope", "SILK2065 4:11: The type 'DayOfWeek' has no member named 'Nope'")]
    [InlineData("DayOfWeek.ToString()", "SILK2067 4:11: 'DayOfWeek.ToString' is not static; use it through a value of type 'DayOfWeek'")]
    [InlineData("Print(DayOfWeek)", "SILK2064 4:7: 'DayOfWeek' is a type and cannot be used as a value")]
    public void NameOfAType_WithoutAPropertyOfThatName_DoesNotSuggestSelf(string statement, string expected)
    {
        foreach (var program in ProgramsWithMember("var X1: Int", statement))
            AssertErrors(program, expected);
    }

    [Fact]
    public void PropertyNamedLikeSeveralImportedTypes_IsMeantUnlessOneHasTheMember()
        => AssertErrors(
            """
            import System.Threading; import System.Timers
            class C(let Timer: Int) {
                func F() { Print(Timer); Print(Timer.CompareTo(1)); Print(Timer.ActiveCount) }
            }
            func Main() { }
            """,
            "SILK2178 3:22: 'Timer' is a type and cannot be used as a value; write 'self.Timer' for the property",
            "SILK2179 3:36: The type 'Timer' has no accessible static member named 'CompareTo'; write 'self.Timer' for the property",
            "SILK2083 3:63: The type name 'Timer' is ambiguous between 'System.Threading.Timer' and 'System.Timers.Timer'; write the full name");

    [Theory]
    [InlineData("var DayOfWeek: DayOfWeek", "DayOfWeek.Mondy", "SILK2065 4:11: The type 'DayOfWeek' has no member named 'Mondy'")]
    [InlineData("var Path: String", "Path.Combin(1)", "SILK2065 4:6: The type 'Path' has no member named 'Combin'")]
    [InlineData("var Point: String", "Point.X", "SILK2067 4:7: 'Point.X' is not static; use it through a value of type 'Point'")]
    [InlineData("var Lib: Int", "Lib.Hidden", "SILK2066 4:5: 'Hidden' is private and cannot be used here")]
    [InlineData("var Lib: Int", "Lib.Inner()", "SILK2066 4:5: 'Inner' is private and cannot be used here")]
    public void MemberThatNeitherTheTypeNorThePropertyHas_IsAnErrorAboutTheType(string property, string statement, string expected)
    {
        foreach (var program in ProgramsWithMember(property, statement))
            AssertErrors($"{program}\nstruct Point(var X: Int)\nclass Lib {{ private let Hidden: Int = 1\nprivate class Inner }}", expected);
    }

    [Fact]
    public void MemberOfAPropertyWhoseTypeFailed_IsMeantForTheProperty()
        => AssertErrors(
            "import Lib.Missing\nclass C(let Path: Missing) { func F() { Path.Nope } }\nclass Path\nfunc Main() { }",
            "SILK2079 1:8: Cannot import 'Lib.Missing': 'Lib' does not exist",
            "SILK2179 2:41: The type 'Path' has no accessible static member named 'Nope'; write 'self.Path' for the property");

    [Fact]
    public void MemberThatThePropertyMayInherit_IsMeantForTheProperty()
        => AssertErrors(
            "class P : Base\nclass C(let Version: P) { func F() { Version.Foo } }\nfunc Main() { }",
            "SILK2014 1:11: The type 'Base' could not be found",
            "SILK2179 2:38: The type 'Version' has no accessible static member named 'Foo'; write 'self.Version' for the property");

    [Fact]
    public void MemberOfThePropertyThatTheParserAbandoned_IsMeantForTheProperty()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors(
            "struct P { let Foo Int = 1 }\nclass C(let Version: P) { func F() { Version.Foo } }\nfunc Main() { }");

        Assert.Equal(
            "The type 'Version' has no accessible static member named 'Foo'; write 'self.Version' for the property",
            Assert.Single(diagnostics).Message);
    }

    [Fact]
    public void MemberOfAPropertyWhoseTypeIsInferred_AddsNoErrorAboutTheInference()
        => AssertErrors(
            """
            class A { let Version = F()
                func F() = Version.Foo }
            class B {
                init { Version.Length; Version.Mondy }
                let Version = "1"
                func F() = Version.Length
                func G() = Version.Mondy
            }
            class C { let Version = Version.Length }
            func Main() { }
            """,
            "SILK2179 2:16: The type 'Version' has no accessible static member named 'Foo'; write 'self.Version' for the property",
            "SILK2179 4:12: The type 'Version' has no accessible static member named 'Length'; write 'self.Version' for the property",
            "SILK2065 4:36: The type 'Version' has no member named 'Mondy'",
            "SILK2179 6:16: The type 'Version' has no accessible static member named 'Length'; write 'self.Version' for the property",
            "SILK2065 7:24: The type 'Version' has no member named 'Mondy'",
            "SILK2179 9:25: The type 'Version' has no accessible static member named 'Length'; write 'self.Version' for the property");

    [Fact]
    public void NameOfAType_WhereThereIsNoSelf_DoesNotSuggestSelf()
        => AssertErrors(
            """
            import System
            class C(let DayOfWeek: Int, let X: Int = DayOfWeek, let Y: Int = DayOfWeek.Nope) {
                init(text: String) { self.init(DayOfWeek) }
                class Inner { func F(): Int = DayOfWeek }
            }
            func Main() { }
            """,
            "SILK2064 2:42: 'DayOfWeek' is a type and cannot be used as a value",
            "SILK2065 2:76: The type 'DayOfWeek' has no member named 'Nope'",
            "SILK2064 3:36: 'DayOfWeek' is a type and cannot be used as a value",
            "SILK2064 4:35: 'DayOfWeek' is a type and cannot be used as a value");

    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public void PropertyNamedLikeAType_AssignedWithoutSelfInAnInit_IsOneError(string kind)
        => AssertErrors(
            $$"""
            import System
            {{kind}} A(day: DayOfWeek) {
                let DayOfWeek: DayOfWeek
                init { DayOfWeek = day }
            }
            {{kind}} B {
                let DayOfWeek: DayOfWeek
                init(day: DayOfWeek) { DayOfWeek = day }
            }
            {{kind}} C(day: DayOfWeek) {
                let DayOfWeek: DayOfWeek
                init { self.DayOfWeek = day }
            }
            {{kind}} D(day: DayOfWeek) {
                let DayOfWeek: DayOfWeek
            }
            func Main() { }
            """,
            "SILK2178 4:12: 'DayOfWeek' is a type and cannot be used as a value; write 'self.DayOfWeek' for the property",
            "SILK2178 8:28: 'DayOfWeek' is a type and cannot be used as a value; write 'self.DayOfWeek' for the property",
            "SILK2138 15:9: Property 'DayOfWeek' must be assigned by an initializer or an 'init' block");

    /// <summary>
    /// A nested type that a class inherits is in scope in its body (rule 4.6.6), but not in its header.
    /// </summary>
    [Fact]
    public void NameOfAnInheritedNestedType_IsTakenOnlyInTheSubclasses()
        => AssertErrors(
            """
            open class Base { class Inner(let N: Int) }
            open class Middle : Base()
            class Outer(Inner: Int) : Middle() {
                func F(Inner: Int): Int = Inner + Inner.Nope
                func G() { let Inner = 2; Print(Inner); for Inner in 1...2 { Print(Inner) } }
                func H(): Int = Inner(1).N
                class Deep { func H(Inner: Int): Int = Inner }
            }
            class Other(Inner: Int) { let X: Int = Inner }
            let Inner = 5
            func Main() { let Inner = Inner; Print(Inner) }
            """,
            "SILK2177 3:13: 'Inner' is the name of a type",
            "SILK2177 4:12: 'Inner' is the name of a type",
            "SILK2177 5:20: 'Inner' is the name of a type",
            "SILK2177 5:49: 'Inner' is the name of a type",
            "SILK2177 7:25: 'Inner' is the name of a type");

    [Fact]
    public void InheritedPropertyNamedLikeAType_InATypeNestedInTheSubclass_DoesNotSuggestSelf()
        => AssertErrors(
            """
            import System
            open class Base(var DayOfWeek: DayOfWeek, private let Version: Version)
            class D : Base(.Friday, .Parse("1.2")) {
                class In { func F(): DayOfWeek = DayOfWeek }
                func G() = Version
            }
            func Main() { }
            """,
            "SILK2064 4:38: 'DayOfWeek' is a type and cannot be used as a value",
            "SILK2064 5:16: 'Version' is a type and cannot be used as a value");

    /// <summary>
    /// The arguments of a base constructor have no <c>self</c> (rule 4.7.2), so the message does not suggest it.
    /// </summary>
    [Fact]
    public void NameOfAType_InTheArgumentsOfABaseConstructor_MeansTheType()
        => AssertErrors(
            """
            import System
            open class Base(let Number: Int)
            class A(let Version: Int) : Base(Version)
            class B(Version: Int) : Base(Version + Version.Nope)
            class C(let Version: String) : Base(Version.Length)
            class D(let Int: String) : Base(Int.Parse("4"))
            class E(Nested: Int) : Base(Nested) { class Nested }
            class F(let Version: Int, x: Int = Version) : Base(x)
            func Main() { }
            """,
            "SILK2064 3:34: 'Version' is a type and cannot be used as a value",
            "SILK2064 8:36: 'Version' is a type and cannot be used as a value",
            "SILK2065 5:45: The type 'Version' has no member named 'Length'",
            "SILK2177 4:9: 'Version' is the name of a type",
            "SILK2177 7:9: 'Nested' is the name of a type");

    /// <summary>
    /// A member with a leading dot is one of the expected type (rule 5.5.13), whatever its name means alone.
    /// </summary>
    [Fact]
    public void MemberWithALeadingDot_IsNotTheTypeOrThePropertyOfItsName()
        => AssertErrors(
            """
            import System
            class Friday(let N: Int)
            class Plan(var Friday: DayOfWeek = .Friday, let Empty: String = .Empty) {
                func F(): Bool = self.Friday == .Friday && .Friday != self.Friday
                func G() { self.Friday = .Friday; Friday = .Friday }
                func H(): DayOfWeek = .Tuesday2
            }
            func Main() {
                let day: DayOfWeek = .Friday
                let friday: Friday = .Friday
            }
            """,
            "SILK2065 10:27: The type 'Friday' has no member named 'Friday'",
            "SILK2065 6:28: The type 'DayOfWeek' has no member named 'Tuesday2'",
            "SILK2178 5:39: 'Friday' is a type and cannot be used as a value; write 'self.Friday' for the property");

    [Fact]
    public void PropertyNamedLikeItsOwnType_IsOneError()
        => AssertErrors(
            """
            class C(let C: Int, let Y: Int = C) { func F(): Int = C + C.Nope }
            struct S { let S: Int = 1
             let T: Int = S }
            func Main() { }
            """,
            "SILK2102 1:13: A member cannot have the name of its type, 'C'",
            "SILK2102 2:16: A member cannot have the name of its type, 'S'");

    /// <summary>
    /// Gets programs with <paramref name="statement"/> on the fourth line, in each kind of code of a class or
    /// struct whose primary constructor declares the property <paramref name="property"/>, and in classes that
    /// inherit it.
    /// </summary>
    private static IEnumerable<string> ProgramsWithMember(string property, string statement)
        =>
        [
            .. new[]
            {
                "class C($) {\nfunc F()",
                "class C($) {\ninit",
                "class C($) {\nvar X: Int get() = 1 set(value)",
                "struct C($) {\nmutating func F()",
                "struct C($) {\ninit",
                $"open class B {{ $ get() {{ return self.{property.Split(' ', ':')[1]} }} set(value) {{ }} }}\nclass C : B() {{ func F()",
                $"open class B {{ $ get() {{ return self.{property.Split(' ', ':')[1]} }} set(value) {{ }} }}\nclass C(n: Int) : B() {{ init",
            }.Select(member => $"import System.IO\n{member.Replace("$", property, StringComparison.Ordinal)} {{\n{statement}\n}}\n}}\nfunc Main() {{ }}"),
        ];
}
