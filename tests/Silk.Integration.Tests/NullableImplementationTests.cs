using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// What a C# class runs for its interface decides whether it implements a member of Silk that is never null (rule 4.10.3), also
/// if that is an explicit implementation or hidden by another member.
/// </summary>
public sealed class NullableImplementationTests
{
    private const string Interfaces = """
        public interface Strict : IUnmarkedPlayer { override func Play(): String }
        public interface StrictDefault : IUnmarkedPlayer { override func Play(): String = "default" }
        public interface StrictTrack : IUnmarkedPlayer { override let Track: String }
        public interface StrictQuiet : IQuietRadio { override func Play(): String; override let Track: String }
        public interface StrictQuietPlay : IQuietRadio { override func Play(): String }
        public interface Caused : IUnmarkedFailure { override let InnerException: Exception }
        public abstract class Secret : SecretSilence(), Strict
        public abstract class Dubbed : DubbedSilence(), Strict
        public abstract class SecretTwice : Secret()
        public abstract class LostTrack : LostTrackPlayer(), StrictTrack
        """;

    [Theory]
    [InlineData("class C : SecretSilence(), Strict", "'Strict.Play(): String'")]
    [InlineData("class C : SecretSilence(), StrictDefault", "'StrictDefault.Play(): String'")]
    [InlineData("class C : SecretSilence(), StrictTrack", "'StrictTrack.Track: String'")]
    [InlineData("class C : SecretSilence(), Strict, StrictTrack", "'Strict.Play(): String' and 'StrictTrack.Track: String'")]
    [InlineData("class C : CoveredSilence(), Strict", "'Strict.Play(): String'")]
    [InlineData("class C : CoveredSilence(), StrictTrack", "'StrictTrack.Track: String'")]
    [InlineData("class C : DubbedSilence(), Strict", "'Strict.Play(): String'")]
    [InlineData("class C : DubbedSilence(), StrictDefault", "'StrictDefault.Play(): String'")]
    [InlineData("class C : DubbedSilence(), StrictTrack", "'StrictTrack.Track: String'")]
    // Only the interface says something about null, and that its members may be null.
    [InlineData("class C : UnmarkedSecret(), StrictQuiet", "'StrictQuiet.Play(): String' and 'StrictQuiet.Track: String'")]
    // The implementation only calls another method.
    [InlineData("class C : RelayedSound(), Strict", "'Strict.Play(): String'")]
    [InlineData("class C : UnmarkedRelay(), StrictQuietPlay", "'StrictQuietPlay.Play(): String'")]
    [InlineData("class C : InternalRelay(), Strict", "'Strict.Play(): String'")]
    [InlineData("class C : SourcePlayer(), Strict", "'Strict.Play(): String'")]
    [InlineData("class C : SourcePlayer(), StrictQuietPlay", "'StrictQuietPlay.Play(): String'")]
    // The C# compiler adds a method that calls the property of the base class.
    [InlineData("class C : Failure(), Caused", "'Caused.InnerException: Exception'")]
    // An abstract class leaves the member to its subclasses.
    [InlineData("class C : Secret()", "'Strict.Play(): String'")]
    [InlineData("class C : SecretTwice()", "'Strict.Play(): String'")]
    [InlineData("class C : Dubbed()", "'Strict.Play(): String'")]
    [InlineData("class C : LostTrack()", "'StrictTrack.Track: String'")]
    public void ImplementationThatMayBeNull_DoesNotImplementOneThatIsNot(string program, string members)
    {
        const string Import = "import System\n";
        const string Main = "\nfunc Main() { }";
        var expected = $"SILK2198 2:7: 'C' does not implement {members}";
        AssertDiagnostics(TestReferences.WithLibrary, $"{Import}{program}\n{Interfaces}{Main}", expected);

        using var library = new SilkLibrary("Lib", Import + Interfaces + Main, TestReferences.WithLibrary);
        AssertDiagnostics(library.Options, $"{Import}{program}{Main}", expected);
    }

    /// <summary>What says that it is never null, or that says nothing where the interface does not either, implements the member.</summary>
    [Fact]
    public Task ImplementationThatIsNeverNull_ImplementsTheMember() => AssertRunsWithLibraryAsync(
        Interfaces,
        """
        class A : SecretSound(), Strict, StrictTrack
        class B : SecretQuietSound(), StrictQuiet
        class C : UnmarkedSecret(), Strict, StrictTrack
        class D : RelayedPart(), Strict
        class E : SureInternalRelay(), Strict
        class F : UnmarkedRelay(), Strict
        class G : SureHumming(), Strict
        class H : ExplainedFailure(), Caused
        func Main() {
            let a = A(); let c = C()
            Print("${(a as Strict).Play()} ${(a as StrictTrack).Track}")
            Print("${(B() as StrictQuiet).Play()} ${(B() as StrictQuiet).Track}")
            Print("${(c as Strict).Play()} ${(c as StrictTrack).Track}")
            Print((D() as Strict).Play())
            Print("${(E() as Strict).Play()} ${(F() as Strict).Play()} ${(G() as Strict).Play()}")
            Print((H() as Caused).InnerException.Message)
        }
        """,
        """
        SecretSound.Play SecretSound.Track
        SecretQuietSound.Play SecretQuietSound.Track
        UnmarkedSecret.Play UnmarkedSecret.Track
        RelayedPart.PlayPart
        SureInternalRelay.PlayPart UnmarkedRelay.PlayPart Humming.Play
        cause

        """,
        TestReferences.WithLibrary);

    /// <summary>A class can implement the member itself, or override what the implementation calls.</summary>
    [Fact]
    public Task ImplementationThatMayBeNull_IsReplaced() => AssertRunsWithLibraryAsync(
        Interfaces + "\npublic open class Relayed : RelayedSound() { protected override func PlayPart(): String = \"Relayed\" }",
        """
        class A : SecretSilence(), Strict { override func Play(): String = "A" }
        class B : DubbedSilence(), Strict { override func Strict.Play(): String = "B" }
        class C : Dubbed() { override func Play(): String = "C" }
        class D : RelayedSound(), Strict { protected override func PlayPart() = "D" }
        class E : Relayed(), Strict
        class F : SecretTwice(), Strict { override func Strict.Play(): String = "F" }
        class G : SecretTwice() { override func Play(): String = "G" }
        func Show(player: Strict) = Print("${player.Play()} ${(player as IUnmarkedPlayer).Play()}")
        func Main() {
            Show(A())
            Show(B())
            Show(C() as Strict)
            Show(D())
            Show(E())
            Show(F())
            Show(G() as Strict)
        }
        """,
        "A A\nB B\nC C\nD D\nRelayed Relayed\nF F\nG G\n",
        TestReferences.WithLibrary);

    /// <summary>A type with an error says nothing about null, so the class has no error of its own.</summary>
    [Theory]
    [InlineData("OpenSilence", "IUnmarkedPlayer", "Play")]
    [InlineData("SecretSilence", "IUnmarkedPlayer", "Play")]
    [InlineData("DubbedSilence", "IUnmarkedPlayer", "Play")]
    [InlineData("SecretItemList", "IItemList", "Items")]
    [InlineData("DubbedItemList", "IItemList", "Items")]
    public void MemberWithAnError_IsTheOnlyErrorReported(string baseClass, string @interface, string method) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $"import System\nclass C : {baseClass}(), I\nfunc Main() {{ }}\ninterface I : {@interface} {{\noverride func {method}() =\nnope }}",
        "SILK2001 6:1: The name 'nope' does not exist in the current context");

    /// <summary>
    /// The class overrides what the implementation calls with a method that is never null, although a program cannot do that yet.
    /// </summary>
    [Fact]
    public void OverrideWithAnError_IsTheOnlyErrorReported() => AssertDiagnostics(
        TestReferences.WithLibrary,
        "import System\ninterface I : IUnmarkedPlayer { override func Play(): String }\nclass C : PartPlayer(), I { override func Part(): String = \"\" }\nfunc Main() { }",
        "SILK2196 3:43: Cannot override 'PartOf.Part' because 'PartOf' is generic, which is not yet supported");

    /// <summary>The elements of an array count, too (rule 10.1.4).</summary>
    [Theory]
    [InlineData("SecretItemList")]
    [InlineData("DubbedItemList")]
    public async Task ArrayOfAnImplementation_WithOtherNulls_DoesNotImplementTheMember(string baseClass)
    {
        const string Interface = "import System\ninterface I : IItemList { override func Items() = \"I.Items\".Split(' ') }\n";
        const string Main = "\nfunc Main() { Print((C() as I).Items()[0]) }";
        AssertDiagnostics(
            TestReferences.WithLibrary,
            $"{Interface}class C : {baseClass}(), I{Main}",
            "SILK2198 3:7: 'C' does not implement 'I.Items(): Array<String>'");
        await AssertRunsAsync($"{Interface}class C : {baseClass}(), I {{ override func I.Items() = \"C.Items\".Split(' ') }}{Main}", "C.Items\n", TestReferences.WithLibrary);
    }

    /// <summary>An explicit implementation with the same array implements the member.</summary>
    [Fact]
    public Task ArrayOfAnImplementation_WithTheSameNulls_ImplementsTheMember() => AssertRunsAsync(
        """
        import System
        interface I : IItemList { override func Items() = "I.Items".Split(' ') }
        class C : SureItemList(), I
        func Main() { Print((C() as I).Items()[0]) }
        """,
        "SureItemList.Items\n",
        TestReferences.WithLibrary);

    private const string FeedInterfaces = """
        import System
        interface Strict : IUnmarkedPlayer { override func Play(): String }
        interface StrictFirst : IUnmarkedFeed { override func First(): String }
        interface StrictItems : IItemList { override func Items() = "StrictItems.Items".Split(' ') }

        """;

    /// <summary>
    /// The type argument of a generic C# base class counts where an explicit implementation calls a member of that class, and
    /// where a closer class hides such a member (rule 10.1).
    /// </summary>
    [Theory]
    [InlineData("GappedFeedPlayer(), Strict", "SILK2198 5:7: 'C' does not implement 'Strict.Play(): String'")]
    // The implementation only calls the public member like it, so that counts as the implementation.
    [InlineData("GappedFeedPlayer(), StrictItems", "SILK2068 5:31: 'Feed.Items' needs generic types, which is not yet supported by the compiler")]
    [InlineData("DubbedGappedFeedList(), StrictFirst", "SILK2198 5:7: 'C' does not implement 'StrictFirst.First(): String'")]
    [InlineData("DubbedGappedFeedList(), StrictItems", "SILK2198 5:7: 'C' does not implement 'StrictItems.Items(): Array<String>'")]
    public void ImplementationThatMayBeNullByATypeArgument_DoesNotImplementOneThatIsNot(string supertypes, string expected) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $"{FeedInterfaces}class C : {supertypes}\nfunc Main() {{ }}",
        expected);

    [Fact]
    public Task ImplementationThatIsNeverNullByATypeArgument_ImplementsTheMember() => AssertRunsAsync(
        FeedInterfaces + """
        class A : FullFeedPlayer(), Strict, StrictItems
        class B : DubbedFullFeedList(), StrictFirst, StrictItems
        func Main() {
            Print("${(A() as Strict).Play()} ${(A() as StrictItems).Items()[0]}")
            Print("${(B() as StrictFirst).First()} ${(B() as StrictItems).Items()[0]}")
        }
        """,
        "full full\nfull full\n",
        TestReferences.WithLibrary);
}
