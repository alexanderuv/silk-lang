using static Silk.Testing.ProgramRunner;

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
