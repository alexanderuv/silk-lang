using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// A type's name always means the type where it is in scope, also beside a property of that name
/// (rules 6.26.1 and 6.26.3).
/// </summary>
public sealed class TypeNameTests
{
    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public Task PropertyNamedLikeAType_IsUsedThroughSelf_AndItsBareNameMeansTheType(string kind) => AssertRunsAsync($$"""
        import System
        {{kind}} Meeting(var DayOfWeek: DayOfWeek) {
            func IsMonday(): Bool = self.DayOfWeek == DayOfWeek.Monday
        }
        func Main() {
            Print(Meeting(DayOfWeek.Monday).IsMonday())
            let meeting = Meeting(DayOfWeek: DayOfWeek.Friday)
            Print("${meeting.IsMonday()} ${meeting.DayOfWeek}")
            var changed = meeting
            changed.DayOfWeek = DayOfWeek.Monday
            Print(changed.IsMonday())
        }
        """, "true\nfalse Friday\ntrue\n");

    [Fact]
    public void LocalNamedLikeAType_AndAPropertyWithoutSelf_AreErrors() => AssertDiagnostics("""
        import System
        class Meeting(var DayOfWeek: DayOfWeek) {
            func IsMonday(): Bool = self.DayOfWeek == DayOfWeek.Monday
            func Day(): DayOfWeek = DayOfWeek
        }
        func F(d: DayOfWeek) {
            let DayOfWeek = d
        }
        func Main() { }
        """,
        "SILK2178 4:29: 'DayOfWeek' is a type and cannot be used as a value; write 'self.DayOfWeek' for the property",
        "SILK2177 7:9: 'DayOfWeek' is the name of a type");

    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public Task PropertyNamedLikeAType_WorksEverywhereThroughSelfOrAnObject(string kind) => AssertRunsAsync($$"""
        import System.IO
        struct Range(var Low: Int) { mutating func Up() { Low++ } }
        {{kind}} Document(let Path: String, let DayOfWeek: DayOfWeek = DayOfWeek.Friday) {
            var Range: Range = Range(1)
            let Version = Version.Parse("2.5")
            var Int: Int
                get() = self.Range.Low * 10
                {{(kind == "struct" ? "mutating " : "")}}set(value) { self.Range = Range(value + Int.Parse("1")) }
            let Char: Char
            init {
                self.Char = Char.ToUpper('a')
                self.Range.Up()
                self.Range.Low += 1
            }
            func Show(): String = "${Path.Combine("x", "y").Length} ${self.Path.Length} ${self.DayOfWeek} ${self.Range.Low} ${self.Version.Minor} ${self.Int} ${self.Char}"
        }
        func Main() {
            var document = Document(Path: "abc")
            Print(document.Show())
            document.Int = 7
            document.Range.Up()
            Print(document.Show())
        }
        """, "3 3 Friday 3 5 30 A\n3 3 Friday 9 5 90 A\n");

    [Fact]
    public Task InheritedPropertyNamedLikeAType_IsUsedThroughSelf() => AssertRunsAsync("""
        import System
        open class Event(var DayOfWeek: DayOfWeek, let Text: String) {
            var Version: Version = .Parse("1.2")
            class Range(let Low: Int)
        }
        open class Middle(day: DayOfWeek) : Event(day, "x")
        class Meeting(day: DayOfWeek) : Middle(day) {
            let Start = self.DayOfWeek
            init { self.DayOfWeek = .Friday; self.Version = .Parse("3.4") }
            func IsFriday(): Bool = self.DayOfWeek == DayOfWeek.Friday
            func Major(): Int = self.Version.Major + Version.Parse("9.9").Minor + Range(100).Low
        }
        func Main() {
            let meeting = Meeting(.Monday)
            Print("${meeting.IsFriday()} ${meeting.Major()} ${meeting.Start}")
            meeting.DayOfWeek = .Sunday
            Print("${meeting.IsFriday()} ${meeting.DayOfWeek}")
        }
        """, "true 112 Monday\nfalse Sunday\n");

    /// <summary>
    /// <c>Load</c> is a property of the .NET class <c>Truck</c>, and also a class. <c>Wheels</c> is a field.
    /// </summary>
    [Fact]
    public async Task InheritedDotNetMemberNamedLikeAType_IsUsedThroughSelf()
    {
        await AssertRunsAsync(
            """
            class Wheels(let Count: Int)
            class Lorry : Truck("big") {
                init { self.Load *= 3; self.Wheels++ }
                func Show(): String = "${self.Load} ${Load(2).CompareTo(Load(1))} ${self.Wheels} ${Wheels(9).Count}"
            }
            func Main() { Print(Lorry().Show()) }
            """,
            "Vehicle: big\n300 1 5 9\n",
            WithLibrary);

        AssertDiagnostics(
            WithLibrary,
            """
            class Wheels
            class MaxWheels
            class Lorry : Truck("big") {
                init { Load *= 3; Wheels++; Load = 1 }
                func F(): Int = Load + Wheels + MaxWheels
                func G() { Load.CompareTo(1); Wheels.CompareTo(1); Load.Nope }
            }
            func Main() { }
            """,
            "SILK2178 4:12: 'Load' is a type and cannot be used as a value; write 'self.Load' for the property",
            "SILK2178 4:23: 'Wheels' is a type and cannot be used as a value; write 'self.Wheels' for the field",
            "SILK2178 4:33: 'Load' is a type and cannot be used as a value; write 'self.Load' for the property",
            "SILK2178 5:21: 'Load' is a type and cannot be used as a value; write 'self.Load' for the property",
            "SILK2178 5:28: 'Wheels' is a type and cannot be used as a value; write 'self.Wheels' for the field",
            "SILK2064 5:37: 'MaxWheels' is a type and cannot be used as a value",
            "SILK2179 6:16: The type 'Load' has no accessible static member named 'CompareTo'; write 'self.Load' for the property",
            "SILK2179 6:35: The type 'Wheels' has no accessible static member named 'CompareTo'; write 'self.Wheels' for the field",
            "SILK2065 6:61: The type 'Load' has no member named 'Nope'");
    }

    /// <summary>
    /// Of the types nested in the .NET class <c>Vehicle</c>, <c>Wheel</c> is public, and <c>Engine</c> is
    /// <c>protected</c>, which its subclasses cannot use yet. Both are in scope there (rules 4.5.6 and 4.6.6).
    /// </summary>
    [Fact]
    public void NameOfATypeNestedInADotNetBaseClass_IsTakenInTheSubclass() => AssertDiagnostics(
        WithLibrary,
        """
        class Car(Engine: Int) : Vehicle() {
            let X: Int = Engine
            func F(Wheel: Int): Int = Wheel
            func G() { let Engine = 1; Print(Engine); let Wheel = 2; Print(Wheel) }
        }
        func Main() { let Engine = 1; let Wheel = 2; Print(Engine + Wheel) }
        """,
        "SILK2177 1:11: 'Engine' is the name of a type",
        "SILK2177 3:12: 'Wheel' is the name of a type",
        "SILK2177 4:20: 'Engine' is the name of a type",
        "SILK2177 4:51: 'Wheel' is the name of a type");

    /// <summary>
    /// The errors are about the property, not about the <c>protected</c> type that its name means.
    /// </summary>
    [Fact]
    public async Task PropertyNamedLikeAProtectedNestedType_IsUsedThroughSelf()
    {
        AssertDiagnostics(
            WithLibrary,
            """
            class Car : Vehicle() {
                class In(var Engine: String) {
                    init { Engine = "a" }
                    func F() { Print(Engine); Print(Engine.Length); Engine = "b"; Engine.Nope }
                }
                func G() { Print(Engine) }
            }
            func Main() { }
            """,
            "SILK2178 3:16: 'Engine' is a type and cannot be used as a value; write 'self.Engine' for the property",
            "SILK2178 4:26: 'Engine' is a type and cannot be used as a value; write 'self.Engine' for the property",
            "SILK2178 4:41: 'Engine' is a type and cannot be used as a value; write 'self.Engine' for the property",
            "SILK2178 4:57: 'Engine' is a type and cannot be used as a value; write 'self.Engine' for the property",
            "SILK2015 4:71: Using a 'protected' member of a base class is not yet supported by the compiler",
            "SILK2015 6:22: Using a 'protected' member of a base class is not yet supported by the compiler");

        await AssertRunsAsync(
            """
            class Car : Vehicle() {
                class In(var Engine: String) {
                    init { self.Engine += "b" }
                    func F(): String = "${self.Engine} ${self.Engine.Length}"
                }
            }
            func Main() { Print(Car.In("a").F()) }
            """,
            "ab 2\n",
            WithLibrary);
    }

    [Fact]
    public Task MemberWithALeadingDot_IsNotTheTypeOfItsName() => AssertRunsAsync("""
        import System
        class Friday(let N: Int)
        class Plan(let Monday: DayOfWeek, let Friday: DayOfWeek = .Friday) {
            func IsFriday(): Bool = self.Friday == .Friday
            func Number(day: DayOfWeek): Int = when day { .Friday -> Friday(2).N; else -> 0 }
        }
        func Main() {
            let day: DayOfWeek = .Friday
            Print(day)
            Print("${Plan(.Monday).IsFriday()} ${Plan(.Monday, .Monday).IsFriday()}")
            Print(Plan(.Monday).Number(.Friday) + Friday(3).N)
        }
        """, "Friday\ntrue false\n5\n");

    [Fact]
    public Task ExamplesOfTheSpec() => AssertRunsAsync("""
        import System.IO
        class Document(let Path: String) {
            func FullPath(): String = Path.Combine("docs", self.Path)
        }
        func Main() {
            let System = "a variable"
            Print(System.Length)
            System.Console.WriteLine("hi")
            Print(Document("a").FullPath().Length)
        }
        """, "10\nhi\n6\n");
}
