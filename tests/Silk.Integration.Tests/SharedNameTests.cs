using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Values that have the name of a type: the member after the dot decides between the
/// value and its own type, and a value hides any other type or namespace.
/// </summary>
public sealed class SharedNameTests
{
    [Fact]
    public Task PropertyNamedLikeItsType_IsTheTypeForAStaticMember() => AssertRunsAsync("""
        class Meeting(var DayOfWeek: System.DayOfWeek) {
            func IsMonday(): Bool = DayOfWeek == DayOfWeek.Monday
            func Text(): String = DayOfWeek.ToString()
            func Move() { DayOfWeek = DayOfWeek.Friday }
            func MoveBack() { self.DayOfWeek = DayOfWeek.Monday }
        }
        struct Slot(let DayOfWeek: DayOfWeek) {
            func IsFriday(): Bool = self.DayOfWeek == DayOfWeek.Friday
        }
        func Main() {
            let meeting = Meeting(DayOfWeek.Monday)
            Print("${meeting.IsMonday()} ${meeting.Text()}")
            meeting.Move()
            Print("${meeting.IsMonday()} ${meeting.Text()} ${Slot(meeting.DayOfWeek).IsFriday()}")
            meeting.MoveBack()
            Print(meeting.Text())
        }
        """, "true Monday\nfalse Friday true\nMonday\n");

    /// <summary>
    /// The value is a local, a parameter, a loop variable, a property, an inherited property and a top-level property.
    /// </summary>
    [Theory]
    [InlineData("func Main() { let Int = 5; Print(Int.Parse(\"40\") + Int); Print(Int.ToString()) }")]
    [InlineData("func F(Int: Int) { Print(Int.Parse(\"40\") + Int); Print(Int.ToString()) }\nfunc Main() { F(5) }")]
    [InlineData("func Main() { for Int in 5...5 { Print(Int.Parse(\"40\") + Int); Print(Int.ToString()) } }")]
    [InlineData("class C(let Int: Int) { func F() { Print(Int.Parse(\"40\") + Int); Print(Int.ToString()) } }\nfunc Main() { C(5).F() }")]
    [InlineData("open class B { let Int: Int = 5 }\nclass C : B() { func F() { Print(Int.Parse(\"40\") + Int); Print(Int.ToString()) } }\nfunc Main() { C().F() }")]
    [InlineData("let Int = 5\nfunc Main() { Print(Int.Parse(\"40\") + Int); Print(Int.ToString()) }")]
    public Task ValueOfABuiltInType_HasItsNameToo(string program) => AssertRunsAsync(program, "45\n5\n");

    /// <summary>
    /// The value is a local, a parameter, a property, an inherited property and a top-level property, and the type is one
    /// that the program declares.
    /// </summary>
    [Theory]
    [InlineData("func Main() { let Part = Part(3); Print(Part.Bolt().Kind); Print(Part.Size) }")]
    [InlineData("func F(Part: Part) { Print(Part.Bolt().Kind); Print(Part.Size) }\nfunc Main() { F(Part(3)) }")]
    [InlineData("class C(let Part: Part) { func F() { Print(Part.Bolt().Kind); Print(Part.Size) } }\nfunc Main() { C(Part(3)).F() }")]
    [InlineData("open class B { let Part: Part = Part(3) }\nclass C : B() { func F() { Print(Part.Bolt().Kind); Print(Part.Size) } }\nfunc Main() { C().F() }")]
    [InlineData("let Part = Part(3)\nfunc Main() { Print(Part.Bolt().Kind); Print(Part.Size) }")]
    public Task ValueOfADeclaredType_HasItsNameToo(string program)
        => AssertRunsAsync($"class Part(let Size: Int) {{ class Bolt {{ let Kind: String = \"bolt\" }} }}\n{program}", "bolt\n3\n");

    [Fact]
    public Task ValueOfAnImportedType_HasItsNameToo() => AssertRunsAsync("""
        import System.Text.Rune
        import System.Version as V
        import System.Environment.SpecialFolder
        func OfRune(Rune: Rune) = "${Rune.IsLetter(Rune)} ${Rune.Value}"
        class Release(let V: V) { func Text(): String = "${V.Parse("3.1").Major} ${V.Major}" }
        func Main() {
            Print(OfRune(Rune('a')))
            Print(Release(V(4, 5)).Text())
            let SpecialFolder = SpecialFolder.System
            Print(SpecialFolder == SpecialFolder.System)
        }
        """, "true 97\n3 4\ntrue\n");

    [Fact]
    public Task ValueOfANestedType_HasItsNameToo() => AssertRunsAsync("""
        let Inner: Outer.Inner = Outer.Inner("top")
        class Outer {
            class Inner(let Name: String) { class Leaf { let Name: String = "leaf" } }
            func OfParameter(Inner: Inner) = "${Inner.Leaf().Name} ${Inner.Name}"
            func OfTopLevelProperty() = "${Inner.Leaf().Name} ${Inner.Name}"
            class Other(let Inner: Inner) { func Text() = "${Inner.Leaf().Name} ${Inner.Name}" }
        }
        func Main() {
            Print(Outer().OfParameter(Outer.Inner("parameter")))
            Print(Outer().OfTopLevelProperty())
            Print(Outer.Other(Outer.Inner("property")).Text())
        }
        """, "leaf parameter\nleaf top\nleaf property\n");

    [Fact]
    public Task Initializer_UsesTheTypeOfItsOwnName() => AssertRunsAsync("""
        let Version: Version = Version.Parse("1.2")
        class Release { let Version: Version = Version.Parse("3.4") }
        func Major(Version: Version = Version.Parse("5.6")) = Version.Major
        func Main() {
            Print("${Version.Major} ${Release().Version.Major} ${Major()}")
            let DayOfWeek: DayOfWeek
            DayOfWeek = DayOfWeek.Friday
            Print(DayOfWeek.ToString())
        }
        """, "1 3 5\nFriday\n");

    [Fact]
    public Task MethodGroupWithStaticOverloads_HasThoseOfTheTypeAndTheValue() => AssertRunsAsync("""
        class Holder(let Gauge: Gauge) {
            func F() {
                Print(Gauge.Read("text"))
                Print(Gauge.Read(7))
                Print(Gauge.Equals(Gauge))
                Print(Gauge.Equals(Gauge, Gauge()))
            }
        }
        func Main() {
            Holder(Gauge()).F()
            let Gauge = Gauge()
            Gauge.Level = 6
            Gauge.Count = 8
            Gauge.Count++
            Print("${Gauge.Read("local")} ${Gauge.Count}")
        }
        """, "value 5 text\ntype 7\ntrue\nfalse\nvalue 6 local 9\n", WithLibrary);

    [Fact]
    public Task InheritedDotNetProperty_HasTheNameOfItsType() => AssertRunsAsync("""
        class Book : Edition() {
            func F() {
                Print(DayOfWeek == DayOfWeek.Monday)
                DayOfWeek = DayOfWeek.Friday
                Print(DayOfWeek.ToString())
                Print(Version.Parse("1.2").Major)
                Version = Version.Parse("3.4")
                Print(Gauge.Read("text") + Gauge.Read(1))
            }
        }
        func Main() { Book().F() }
        """, "true\nFriday\n1\nvalue 5 texttype 1\n", WithLibrary);

    /// <summary>As in C#, the property stays hidden also where a value is meant.</summary>
    [Fact]
    public async Task InheritedDotNetProperty_IsHiddenByATypeOfTheLibrary()
    {
        await AssertRunsAsync("class Book : Reprint() { func F() { Print(DayOfWeek.Text) } }\nfunc Main() { Book().F() }", "Reprint.DayOfWeek\n", WithLibrary);
        AssertDiagnostics(WithLibrary, "func Main() { Print(Reprint().DayOfWeek) }", "SILK2072 1:31: 'Reprint.DayOfWeek' is static; use it through the type 'Reprint'");
    }

    /// <summary>
    /// An interface still has a member that a library class hides behind a type, and a call finds a hidden method in that class.
    /// </summary>
    [Fact]
    public Task MembersHiddenByTypesOfTheLibrary_AreUsedThroughAnInterfaceAndInACall() => AssertRunsAsync("""
        interface Printed {
            var Proof: Int get() = 1
            func Sheet(copies: Int = 1): String = "Printed"
            func Roller(copies: Int = 1): String = "Printed"
        }
        class Paper : LatePress(), Printed { func F() { Print("${Proof} ${self.Proof}") } }
        func OfTested(value: Printed) { if value is LatePress { Print("${value.Proof} ${value.Sheet()} ${value.Roller()}") } }
        func Main() {
            Paper().F()
            OfTested(Paper())
        }
        """, "10 10\n10 Press Press\n", WithLibrary);

    /// <summary>
    /// An event of the base class comes before a default, and <c>super</c> doesn't run a default that the base class implements.
    /// </summary>
    [Fact]
    public void MembersOfTheBaseClassThatHide_ComeBeforeDefaults() => AssertDiagnostics(
        WithLibrary,
        """
        interface Printed { var Proof: Int get() = 1; var Rolled: Int get() = 2; var Folded: Int get() = 3 }
        class Paper : LatePress(), Printed {
            func F() { Print(Rolled); Print(self.Rolled); Print(super.Proof) }
            func G() { Print(Folded); Print(self.Folded) }
        }
        func Main() { }
        """,
        "SILK2068 3:22: 'LatePress.Rolled' needs events, which is not yet supported by the compiler",
        "SILK2068 3:42: 'LatePress.Rolled' needs events, which is not yet supported by the compiler",
        "SILK2072 3:63: 'LatePress.Proof' is static; use it through the type 'LatePress'",
        "SILK2068 4:22: 'LatePress.Folded' needs events, which is not yet supported by the compiler",
        "SILK2068 4:42: 'LatePress.Folded' needs events, which is not yet supported by the compiler");

    [Fact]
    public void ValueThatMayBeNull_IsReportedWhereItIsMeant() => AssertDiagnostics(WithLibrary, """
        class Book : Edition() {
            func F() {
                Version.Major
                Version.Equals(Version.Parse("1.2"))
            }
        }
        func Main() { }
        """,
        "SILK2351 3:17: Cannot use 'Major' on a value of type 'Version?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy");

    [Fact]
    public Task TypeWithTheNameOfAValue_IsNamedInATypePositionAndInACall() => AssertRunsAsync("""
        open class Base(let Number: Int)
        class Release(let Version: Int) : Base(Version)
        class Later(let Version: System.Version) : Base(Version.Major + Version.Parse("1.2").Minor)
        interface Counted { var Part: Int get() = 1 }
        open class Whole { class Part { let Size: Int = 8 } }
        class Both : Whole(), Counted { func F() { Print("${Part} ${self.Part} ${Part.ToString()} ${Part().Size}") } }
        func OfTested(value: Counted) { if value is Whole { Print(value.Part) } }
        func Main() {
            Both().F()
            Print("${Both().Part} ${Whole.Part().Size}")
            OfTested(Both())
            let Random = 4
            let s: Random = Random()
            Print(s.Next(1) + Random)
            Print(Release(7).Number)
            Print(Later(System.Version(3, 0)).Number)
        }
        """, "1 1 1 8\n1 8\n1\n4\n7\n5\n");

    /// <summary>
    /// The first part of a name is a namespace where the type of that name has no member with the next part.
    /// </summary>
    [Fact]
    public Task TypeWithTheNameOfANamespace_LeavesTheNamespaceUsable() => AssertRunsAsync("""
        class System { let Name: String = "type" }
        func Main() {
            System.Console.WriteLine("namespace")
            Print(System().Name)
        }
        """, "namespace\ntype\n");

    [Fact]
    public void TypeWithTheNameOfANamespace_AndAGenericTypeOfTheNextName_IsMeant() => AssertDiagnostics(
        WithLibrary,
        "import System.LatePress\nclass System : LatePress()\nfunc Main() { System.Gauge.Read(1) }",
        "SILK2068 3:22: 'LatePress.Gauge' needs generic types, which is not yet supported by the compiler");

    [Fact]
    public Task ArgumentsOfSuper_CanUseAParameterOrATypeOfOneName() => AssertRunsAsync("""
        open class Base(let Number: Int)
        class Release : Base {
            let Version: System.Version
            init(Version: System.Version) : super(Version.Major + Version.Parse("1.2").Minor) {
                self.Version = Version
            }
            init(Random: Int) : super(Random) {
                Version = Version.Parse("5.6")
            }
            init() : super(Version.Parse("8.9").Minor) {
                Version = Version.Parse("8.9")
            }
        }
        func Main() {
            let first = Release(System.Version(3, 0))
            Print("${first.Number} ${first.Version.Major}")
            let second = Release(7)
            Print("${second.Number} ${second.Version.Major}")
            let third = Release()
            Print("${third.Number} ${third.Version.Major}")
        }
        """, "5 3\n7 5\n9 8\n");

    [Theory]
    [InlineData("func Main() {\nlet Random = 4\nRandom.Shared.Next() }", "3:8")]
    [InlineData("func F(Random: Int) {\n\nRandom.Shared.Next() }\nfunc Main() { }", "3:8")]
    [InlineData("func Main() {\nfor Random in 1...2 {\nRandom.Shared.Next() } }", "3:8")]
    [InlineData("class C(let Random: Int) {\nfunc F() {\nRandom.Shared.Next() } }\nfunc Main() { }", "3:8")]
    [InlineData("open class B { let Random: Int = 4 }\nclass C : B() { func F() {\nRandom.Shared.Next() } }\nfunc Main() { }", "3:8")]
    [InlineData("let Random = 4\nfunc Main() {\nRandom.Shared.Next() }", "3:8")]
    public void ValueOfAnotherType_HidesTheType(string program, string position)
        => AssertDiagnostics(WithLibrary, program, $"SILK2250 {position}: The type 'Int' has no member named 'Shared'; 'Random' is a value here, not a type");

    /// <summary>
    /// What is before the dot is the type where a value would not have the member, also for one that cannot be used.
    /// </summary>
    [Theory]
    [InlineData("Gauge.Read(true)", "SILK2055 2:7: No overload of 'Gauge.Read' accepts these arguments")]
    [InlineData("Gauge.Read(missing)", "SILK2001 2:12: The name 'missing' does not exist in the current context")]
    [InlineData("Gauge.Missing()", "SILK2065 2:7: The type 'Gauge' has no member named 'Missing'")]
    [InlineData("Gauge.Level()", "SILK2058 2:7: 'Level' is a field of type 'Int' and cannot be called")]
    public void ErrorInACall_IsAboutTheMember(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"class Meter(let Other: Int) : Gauge() {{ func F(Gauge: Gauge) {{\n{statement} }} }}\nfunc Main() {{ }}", expected);

    [Fact]
    public Task ProtectedMemberForSubclasses_IsUsedThroughTheType() => AssertRunsAsync("""
        class Car : Vehicle() {
            func F(Vehicle: Vehicle) { Print(Vehicle.Engine()) }
        }
        class Meter : Gauge() {
            func F(Gauge: Gauge) { Print(Gauge.Reset()) }
        }
        func Main() { Car().F(Vehicle()); Meter().F(Gauge()) }
        """, "Vehicle: vehicle\nVehicle: vehicle\nSystem.Vehicle+Engine\nreset\n", WithLibrary);

    /// <summary>
    /// A <c>DateTime?</c> is not a <c>DateTime</c>, since that is a value type.
    /// </summary>
    [Fact]
    public void NullableValue_DoesNotHaveTheNameOfItsType() => AssertDiagnostics(WithLibrary, """
        class Book : Edition() {
            func F() { DateTime.Now }
        }
        func Main() { }
        """, "SILK2251 2:25: 'System.DateTime.Now' is static, and 'DateTime' is a value here, not a type");

    /// <summary>
    /// A <c>protected</c> property hides a type of its name as any other does.
    /// </summary>
    [Theory]
    [InlineData("Edition", "")]
    [InlineData("Paper", "open class Paper { protected let Random: Int = 4; protected let Guid: System.Guid = System.Guid() }")]
    public async Task InheritedProtectedProperty_IsTheTypeOnlyIfItHasThatType(string baseClass, string declaration)
    {
        AssertDiagnostics(WithLibrary, $$"""
            class Book : {{baseClass}}() {
                func F() {
                    Random.Shared
                    Random.Shared.Next()
                }
            }
            func Main() { }
            {{declaration}}
            """,
            "SILK2250 3:16: The type 'Int' has no member named 'Shared'; 'Random' is a value here, not a type",
            "SILK2250 4:16: The type 'Int' has no member named 'Shared'; 'Random' is a value here, not a type");

        await AssertRunsAsync($$"""
            class Book : {{baseClass}}() {
                func F() { Print("$Random ${Guid.Empty == Guid.Parse("00000000-0000-0000-0000-000000000000")} ${Guid.ToString().Length}") }
            }
            func Main() { Book().F() }
            {{declaration}}
            """, "4 true 36\n", WithLibrary);
    }
}
