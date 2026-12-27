using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Arrays without nulls that are assigned to .NET properties, fields and indexers whose arrays may hold them (rule 10.1.4).
/// </summary>
public sealed class ArrayAssignmentTests
{
    private const string Words = "let words = \"a b\".Split(' ')\n";

    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{Words}{body}\n}}", expectedOutput, WithLibrary);

    private static void AssertErrors(string statements, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{Words}{statements}\n}}", expected);

    [Fact]
    public Task PropertyOrField_OfAnObject() => AssertBodyRunsAsync("""
        let person = Person()
        person.Nicknames = words
        person.Aliases = words
        Print("${person.Nicknames[1]} ${person.Aliases[1]}")
        let list = Playlist()
        list.Guests = words
        Print(list.Guests?.Length)
        """, "b b\n2\n");

    [Fact]
    public Task PropertyOrField_OfAType() => AssertBodyRunsAsync("""
        Playlist.Genres = words
        Playlist.Labels = words
        Mixtape.Notes = words
        Print("${Playlist.Genres[1]} ${Playlist.Labels[1]} ${Mixtape.Notes?.Length}")
        """, "b b 2\n");

    /// <summary>The setter also takes null, although the getter gives none (rule 10.1.1).</summary>
    [Fact]
    public Task PropertyThatAllowsNull() => AssertBodyRunsAsync("""
        let list = Playlist()
        list.Bonus = words
        Print(list.Bonus[1])
        list.Bonus = null
        Print(list.Bonus.Length)
        list.Bonus = Person().Lines()
        Print(list.Bonus.Length)
        """, "b\n1\n1\n");

    [Fact]
    public Task MemberWithoutAnnotations() => AssertBodyRunsAsync("""
        let tape = Mixtape()
        tape.Lines = "a,b,c".Split(',')
        Print(tape.Lines?.Length)
        tape.Lines = null
        Print(tape.Lines?.Length ?? 0)
        tape.Sides = Arrays.Nested()
        Print(tape.Sides?[0]?[1])
        let legacy = Legacy()
        legacy.Titles = words
        legacy["key"] = words
        Print("${legacy.Titles?.Length} ${legacy["key"]?.Length}")
        """, "3\n0\nb\n2 2\n");

    [Fact]
    public Task Indexer_WhoseValueIsAnArray() => AssertBodyRunsAsync("""
        let list = Playlist()
        list[0] = words
        Print(list[0][1])
        let none: Playlist? = null
        none?[0] = words
        let some: Playlist? = list
        some?[0] = "c d".Split(' ')
        Print(list[0][1])
        """, "b\nd\n");

    [Fact]
    public Task SafeCall() => AssertBodyRunsAsync("""
        let none: Person? = null
        none?.Nicknames = words
        let person: Person? = Person()
        person?.Nicknames = words
        person?.Aliases = words
        Print("${person?.Nicknames?.Length} ${person?.Aliases?[1]}")
        """, "2 b\n");

    [Fact]
    public Task ArrayOfArrays() => AssertBodyRunsAsync("""
        let list = Playlist()
        list.Sides = Arrays.Nested()
        list.Discs = Arrays.Nested()
        Print("${list.Sides[1][0]} ${list.Discs?[0]?[1]}")
        list.Discs = list.Sides
        Print(list.Discs?[1]?[0])
        list.Discs = Person().Pages()
        Print(list.Discs?[0]?[0])
        """, "c b\nc\na\n");

    /// <summary>The value may be null where the member may be, and each branch of a conditional converts.</summary>
    [Fact]
    public Task ValueOfAnyForm() => AssertBodyRunsAsync("""
        let person = Person()
        let list = Playlist()
        list.Guests = person.Lines()
        Print(list.Guests == null)
        person.Nicknames = true ? words : person.Parts()
        Print(person.Nicknames[1])
        person.Nicknames = person.Lines() ?? words
        Print(person.Nicknames[1])
        person.Nicknames = list.Guests ?? words
        Print(person.Nicknames[1])
        person.Nicknames = person.Lines() ?? person.Parts()
        list.Guests = list.Guests ?? person.Nicknames
        Print(list.Guests?[1] == null)
        Print(person.Nicknames[1] == null)
        person.Aliases = if person.Age > 0 { words } else { person.Parts() }
        Print(person.Aliases[1])
        person.Aliases = when person.Age { 1 -> person.Parts(); else -> words }
        Print(person.Aliases[1])
        """, "true\nb\nb\nb\ntrue\ntrue\nb\nb\n");

    /// <summary>The struct is changed in a copy, which is then stored back (rule 4.4.2).</summary>
    [Fact]
    public Task MemberOfAStruct() => AssertBodyRunsAsync("""
        var sleeve = Sleeve()
        sleeve.Front = words
        sleeve.Back = words
        let list = Playlist()
        list.Sleeve = sleeve
        list.Sleeve.Front = "c d".Split(' ')
        list.Sleeve.Back = true ? "e f".Split(' ') : null
        list.Sleeve.Back = list.Sleeve.Back
        Print("${sleeve.Front?[1]} ${sleeve.Back?[1]} ${list.Sleeve.Front?[1]} ${list.Sleeve.Back?[1]}")
        """, "b b d f\n");

    [Fact]
    public Task InheritedMember_OfASilkClass() => AssertRunsAsync("""
        class Record : Playlist {
            init(tracks: String) : super() {
                Tracks = tracks.Split(' ')
                self.Tracks = tracks.Split(' ')
                Notes = tracks.Split(' ')
            }
            func Fill() {
                Notes = "c d".Split(' ')
                self.Guests = "e f".Split(' ')
                Genres = "g h".Split(' ')
            }
        }
        func Main() {
            let record = Record("a b")
            Print("${record.Tracks[1]} ${record.Notes[1]}")
            record.Fill()
            Print("${record.Notes[1]} ${record.Guests?[1]} ${Playlist.Genres[1]}")
            record.Notes = "i j".Split(' ')
            Print(record.Notes[1])
        }
        """, "b b\nd f h\nj\n", WithLibrary);

    /// <summary>An override is a member of Silk, but <c>super</c> has the one of .NET.</summary>
    [Fact]
    public Task SuperOfAnOverride_IsAMemberOfNet() => AssertRunsAsync("""
        class Record : Playlist() {
            override var Notes = Person().Parts()
            func Fill() {
                super.Notes = "a b".Split(' ')
                Print("${super.Notes[1]} ${Notes[1] == null}")
            }
        }
        func Main() {
            Record().Fill()
        }
        """, "b true\n", WithLibrary);

    [Fact]
    public void MemberOfSilk_TakesOnlyItsOwnType() => AssertDiagnostics(WithLibrary, """
        class Record : Playlist() {
            override var Notes = Person().Parts()
            var Own = Person().Parts()
        }
        func Main() {
            let record = Record()
            record.Notes = "a b".Split(' ')
            record.Own = "a b".Split(' ')
        }
        """,
        "SILK2009 7:20: Cannot convert type 'Array<String>' to 'Array<String?>'",
        "SILK2009 8:18: Cannot convert type 'Array<String>' to 'Array<String?>'");

    /// <summary>A property that a library declares in Silk takes only its own type too, but one that it inherits from C# does not.</summary>
    [Fact]
    public async Task MemberOfASilkLibrary_IsOneOfSilk()
    {
        using var library = new SilkLibrary("Records", """
            public open class Record() : Playlist() {
                override var Notes = Person().Parts()
                public var Own = Person().Parts()
            }
            func Main() { }
            """, WithLibrary);

        AssertDiagnostics(library.Options, """
            class Single() : Record() {
                func Fill() {
                    Notes = "a b".Split(' ')
                    super.Notes = "a b".Split(' ')
                }
            }
            func Main() {
                let record = Record()
                record.Notes = "a b".Split(' ')
                record.Own = "a b".Split(' ')
                (record as Record?)?.Own = "a b".Split(' ')
            }
            """,
            "SILK2009 3:17: Cannot convert type 'Array<String>' to 'Array<String?>'",
            "SILK2009 4:23: Cannot convert type 'Array<String>' to 'Array<String?>'",
            "SILK2009 9:20: Cannot convert type 'Array<String>' to 'Array<String?>'",
            "SILK2009 10:18: Cannot convert type 'Array<String>' to 'Array<String?>'",
            "SILK2009 11:32: Cannot convert type 'Array<String>' to 'Array<String?>'");
        await AssertRunsAsync("""
            func Main() {
                let record = Record()
                record.Own = Person().Parts()
                record.Guests = "a b".Split(' ')
                record[0] = "c d".Split(' ')
                Print("${record.Own[0]} ${record.Guests?[1]} ${record[0][1]}")
            }
            """, "a b d\n", library.Options);
    }

    [Fact]
    public void ArrayThatMayHoldNulls_IsNotAssignedToOneWithoutThem() => AssertErrors("""
        let person = Person()
        person.Names = person.Parts()
        person.Titles = person.Parts()
        (person as Person?)?.Names = person.Parts()
        FullManifest().Labels = true ? person.Parts() : words
        Playlist().Sides = person.Pages()
        """,
        "SILK2009 4:16: Cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2009 5:17: Cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2009 6:30: Cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2009 7:32: Cannot convert type 'Array<String?>' to 'Array<String>'",
        "SILK2009 8:20: Cannot convert type 'Array<Array<String>?>' to 'Array<Array<String?>>'");

    /// <summary>Only null is in the way, which the array itself may be.</summary>
    [Fact]
    public void ArrayThatMayBeNull_IsNotAssignedToOneThatIsNot() => AssertErrors(
        "Person().Nicknames = Person().Lines()",
        "SILK2009 3:22: Cannot convert type 'Array<String>?' to 'Array<String?>'");
}
