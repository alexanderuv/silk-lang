using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// What the type argument of a generic C# base class says about null counts for each inherited member that has the type
/// parameter, so it decides whether that implements a member of an interface (rules 4.10.3 and 10.1).
/// </summary>
public sealed class NullableTypeArgumentTests
{
    private const string Interfaces = """
        public interface Firsts { func First(): String }
        public interface Lasts { let Last: String }
        public interface Defaulted { func First(): String = "default" }
        public interface Narrowed : IGappedFeed { override func First(): String }
        """;

    /// <summary>
    /// A member that may be null because of the type argument needs generic types as it does for an interface of the program,
    /// which is reported for that of a library or of C# as well.
    /// </summary>
    [Theory]
    [InlineData("GappedFeed(), Firsts", "Feed.First")]
    [InlineData("GappedFeed(), Lasts", "Feed.Last")]
    [InlineData("GappedFeed(), Defaulted", "Feed.First")]
    [InlineData("GappedFeed(), Narrowed", "Feed.First")]
    [InlineData("GappedFeed(), IFeed", "Feed.First", "Feed.Last")]
    [InlineData("GappedRelayFeed(), IFeed", "Feed.First", "Feed.Last")]
    [InlineData("LooseTextFeed(), IFeed", "Feed.First", "Feed.Last")]
    [InlineData("GappedMemberFeed(), IFeed", "Feed.First", "Feed.Last")]
    [InlineData("UnmarkedFeed(), IFeed", "Feed.First", "Feed.Last")]
    [InlineData("FullSource(), IFeed", "UnmarkedSource.First", "UnmarkedSource.Last")]
    [InlineData("GappedSource(), IFeed", "UnmarkedSource.First", "UnmarkedSource.Last")]
    [InlineData("GappedFeed(), IManifest", "Feed.Items", "Feed.Rows", "Feed.Tags", "Feed.Labels")]
    [InlineData("GappedBatchFeed(), IBatchFeed", "Feed.First")]
    // The hidden member fits, but only a bridge would run it.
    [InlineData("GappedHidingFeed(), IItemList", "HidingFeed.Items")]
    // The caller of the interface could store null in the array.
    [InlineData("FullFeed(), IGappedManifest", "Feed.Items", "Feed.Rows", "Feed.Tags", "Feed.Labels")]
    public void MemberWithOtherNullsThanTheInterface_NeedsGenericTypes(string supertypes, params string[] members)
    {
        var column = "class C : ".Length + supertypes.IndexOf(' ') + 2;
        using var library = new SilkLibrary("Lib", $"import System\n{Interfaces}\nfunc Main() {{ }}", WithLibrary);
        AssertDiagnostics(
            library.Options,
            $"import System\nclass C : {supertypes}\nfunc Main() {{ }}",
            [.. members.Select(member => $"SILK2068 2:{column}: '{member}' needs generic types, which is not yet supported by the compiler")]);
    }

    /// <summary>
    /// An abstract class of a library leaves such a member to its subclasses, also if the class with the type argument is
    /// further up.
    /// </summary>
    [Fact]
    public void MemberWithOtherNullsThanTheInterface_IsLeftOutByAnAbstractClass()
    {
        using var library = new SilkLibrary(
            "Lib", "import System; public open class Base : GappedFeed(); public abstract class Mid : Base(), IFeed; func Main() { }", WithLibrary);
        AssertDiagnostics(
            library.Options,
            "class C : Mid(); func Main() { }",
            "SILK2068 1:7: 'Feed.First' needs generic types, which is not yet supported by the compiler",
            "SILK2068 1:7: 'Feed.Last' needs generic types, which is not yet supported by the compiler");
    }

    /// <summary>No value reaches the program without the interface either, whatever the type argument says.</summary>
    [Theory]
    [InlineData("GappedFeed().First()", "2:44: 'Feed.First'")]
    [InlineData("FullFeed().First()", "2:42: 'Feed.First'")]
    [InlineData("GappedFeed().Last", "2:44: 'Feed.Last'")]
    [InlineData("GappedFeed().Items()[0]", "2:44: 'Feed.Items'")]
    public void InheritedMember_NeedsGenericTypes(string value, string expected) => AssertDiagnostics(
        WithLibrary,
        $"import System\nfunc Main() {{ let s: String = {value} }}",
        $"SILK2068 {expected} needs generic types, which is not yet supported by the compiler");

    /// <summary>
    /// A member implements the interface if the two say the same about null, if the type argument is a value type, or if one says
    /// nothing. An attribute on the member, an override and an interface of the C# class itself come before the type argument.
    /// </summary>
    [Fact]
    public async Task MemberWithTheNullsOfTheInterface_ImplementsIt()
    {
        using var library = new SilkLibrary("Lib", $"import System\n{Interfaces}\nfunc Main() {{ }}", WithLibrary);
        await AssertRunsAsync("""
            import System
            class Full : FullFeed(), IFeed, IManifest, ICheckedFeed, Firsts, Lasts, Defaulted, Narrowed, IGappedFeed
            class Gapped : GappedFeed(), IGappedFeed, IGappedManifest, ICheckedFeed
            class Number : NumberFeed(), INumberFeed
            class GappedNumber : GappedNumberFeed(), IGappedNumberFeed
            class FullRelay : FullRelayFeed(), IFeed, IManifest
            class GappedRelay : GappedRelayFeed(), IGappedFeed, IGappedManifest
            class LooseText : LooseTextFeed(), IGappedFeed, IGappedManifest
            class GappedMember : GappedMemberFeed(), IGappedFeed
            class Batch : FullBatchFeed(), IBatchFeed
            class Hiding : FullHidingFeed(), IItemList
            class Filled : FilledFeed(), IFeed, Firsts, Lasts
            class Listed : ListedFeed(), IFeed
            class Unmarked : UnmarkedFeed(), IGappedFeed
            class Source : FullSource(), IGappedFeed
            func Show(f: IFeed) = Print("${f.First()} ${f.Last}")
            func Show(f: IGappedFeed) = Print("${f.First()} ${f.Last}")
            func Show(m: IManifest) = Print("${m.Items()[0]} ${m.Rows()[0][0]} ${m.Tags[0]} ${m.Labels[0]}")
            func Show(m: IGappedManifest) = Print("${m.Items()[0]} ${m.Rows()[0][0]} ${m.Tags[0]} ${m.Labels[0]}")
            func Main() {
                let full = Full()
                Show(full as IFeed)
                Show(full as IGappedFeed)
                Show(full as IManifest)
                Print("${(full as ICheckedFeed).Checked()} ${(full as Firsts).First()} ${(full as Lasts).Last} ${(full as Defaulted).First()} ${(full as Narrowed).First()}")
                Show(Gapped() as IGappedFeed)
                Show(Gapped() as IGappedManifest)
                Print("${(Number() as INumberFeed).First()} ${(Number() as INumberFeed).Items()[0]}")
                Print("${(GappedNumber() as IGappedNumberFeed).First()} ${(GappedNumber() as IGappedNumberFeed).Items()[0]}")
                Show(FullRelay() as IFeed)
                Show(FullRelay() as IManifest)
                Show(GappedRelay() as IGappedFeed)
                Show(LooseText() as IGappedFeed)
                Show(GappedMember() as IGappedFeed)
                Print((Batch() as IBatchFeed).First()[0])
                Print((Hiding() as IItemList).Items()[0])
                Show(Filled() as IFeed)
                Print("${(Filled() as Firsts).First()} ${(Filled() as Lasts).Last}")
                Show(Listed() as IFeed)
                Show(Unmarked() as IGappedFeed)
                Show(Source() as IGappedFeed)
            }
            """, """
            full full
            full full
            full full full full
            full full full full full
            null null
            null null null null
            7 7
            null null
            relayed relayed
            relayed relayed relayed relayed
            null null
            null null
            null null
            batch
            hiding
            filled filled last
            filled filled last
            null null
            unmarked unmarked
            source source

            """, library.Options);
    }

    /// <summary>A class can still implement the member itself, with an explicit implementation.</summary>
    [Fact]
    public async Task MemberWithOtherNullsThanTheInterface_IsReplacedByAnExplicitOne()
    {
        using var library = new SilkLibrary("Lib", $"import System\n{Interfaces}\nfunc Main() {{ }}", WithLibrary);
        await AssertRunsAsync("""
            import System
            class C : GappedFeed(), IFeed, IGappedFeed, Firsts {
                override func IFeed.First(): String = "own"
                override let IFeed.Last: String = "own last"
                override func Firsts.First(): String = "own first"
            }
            func Main() {
                let c = C()
                Print("${(c as IFeed).First()} ${(c as IFeed).Last} ${(c as Firsts).First()} ${(c as IGappedFeed).First()} ${(c as IGappedFeed).Last}")
            }
            """, "own own last own first null null\n", library.Options);
    }
}
