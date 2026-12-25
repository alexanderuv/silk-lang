using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes of a program that have an interface of .NET, and inherit from a .NET class without it members that hide others with
/// <c>new</c> (rules 4.10 and 4.10.3).
/// </summary>
public sealed class HiddenDotNetMemberTests
{
    /// <summary>
    /// A call through the interface runs the member that hides the other, whether it is virtual or not, and also in a subclass
    /// of a class of the program and below a generic class.
    /// </summary>
    [Fact]
    public Task MembersThatHideOthers_ImplementTheInterface()
        => AssertRunsAsync(
            """
            import System
            class A : CleanTape(), IPlayer
            class B : RemixTape(), IPlayer
            class C : LiveTape(), IPlayer
            abstract class Base : CleanTape()
            class D : Base(), IPlayer
            class E : ShortLoop(), IPlayer, IEcho
            class F : CleanTape(), IDefaultPlayer
            interface Titled : ITitled { override let Title: String }
            class G : CleanTape(), Titled
            func Show(player: IPlayer) {
                player.Title += "!"
                Print("${player.Play()} ${player.Title}")
            }
            func Main() {
                let a = A()
                Show(a)
                Print("${a.Play()} ${a.Title}")
                Show(B())
                Show(C())
                Show(D())
                Show(E())
                let echo: IEcho = E()
                Print(echo.Echo(1))
                let f: IDefaultPlayer = F()
                Print(f.Play())
                let g: Titled = G()
                Print("${g.Title} ${(g as ITitled).Title}")
            }
            """,
            """
            CleanTape.Play CleanTape.Title!
            CleanTape.Play CleanTape.Title!
            RemixTape.Play RemixTape.Title!
            LiveTape.Play LiveTape LiveTape RemixTape.Title!
            CleanTape.Play CleanTape.Title!
            ShortLoop.Play ShortLoop.Title!
            ShortLoop.Echo 1
            CleanTape.Play
            CleanTape.Title CleanTape.Title

            """,
            WithLibrary);

    /// <summary>
    /// One with a more specific type leaves the member to the hidden one of exactly the type, as in C#. An override with a more
    /// specific type is no other member.
    /// </summary>
    [Fact]
    public Task MembersThatHideOthersWithAMoreSpecificType_LeaveTheInterfaceToThem()
        => AssertRunsAsync(
            """
            import System
            interface Loader { func Load(): Any; let Origin: Any }
            class A : CleanTape(), ILoader, Loader
            class B : LiveTape(), ILoader, Loader
            class C : DubbedTape(), ILoader, Loader
            class D : StringLoader(), ILoader, Loader
            func Show(loader: ILoader) {
                let own = loader as Loader
                Print("${loader.Load()} ${loader.Origin} ${own.Load()} ${own.Origin}")
            }
            func Main() { Show(A()); Show(B()); Show(C()); Show(D()); Print(A().Load()) }
            """,
            """
            Tape.Load Tape.Origin Tape.Load Tape.Origin
            Tape.Load Tape.Origin Tape.Load Tape.Origin
            DubbedTape.Load DubbedTape.Origin DubbedTape.Load DubbedTape.Origin
            Tape.Load Tape.Origin Tape.Load Tape.Origin
            CleanTape.Load

            """,
            WithLibrary);

    /// <summary>
    /// If none has exactly the type, the closest one with a more specific type implements the interface member, which C# rejects.
    /// It also implements the member that an interface of the program overrides with a more specific type.
    /// </summary>
    [Fact]
    public Task MembersWithAMoreSpecificType_ImplementTheInterfaceIfNoOtherDoes()
        => AssertRunsAsync(
            """
            import System
            interface Loader { func Load(): Any; let Origin: Any }
            interface TextLoader : ILoader { override func Load(): String; override let Origin: String }
            interface OwnTextLoader : Loader { override func Load(): String; override let Origin: String }
            class A : ShortClip(), ILoader, Loader
            class B : CleanTape(), TextLoader, OwnTextLoader
            func Show(loader: ILoader, own: Loader) { Print("${loader.Load()} ${loader.Origin} ${own.Load()} ${own.Origin}") }
            func Main() {
                let a = A()
                Show(a, a)
                let b = B()
                Show(b, b)
                let text: TextLoader = b
                let ownText: OwnTextLoader = b
                Print("${text.Load()} ${text.Origin} ${ownText.Load()} ${ownText.Origin}")
            }
            """,
            """
            ShortClip.Load ShortClip.Origin ShortClip.Load ShortClip.Origin
            CleanTape.Load CleanTape.Origin CleanTape.Load CleanTape.Origin
            CleanTape.Load CleanTape.Origin CleanTape.Load CleanTape.Origin

            """,
            WithLibrary);

    /// <summary>
    /// A member that could not implement the interface leaves that to the one that it hides, as in C#. So does one of a class
    /// whose .NET base class has the interface itself.
    /// </summary>
    [Fact]
    public Task MembersThatCannotImplementTheInterface_LeaveItToTheHiddenOnes()
        => AssertRunsAsync(
            """
            import System
            class A : SecretTape(), IPlayer
            class B : InternalTape(), IPlayer
            class C : SharedTape(), IPlayer
            class D : CountedTape(), IPlayer, ILoader
            class E : LockedTape(), ITitled
            class F : Reissue(), IPlayer
            func Show(player: IPlayer) {
                player.Title += "!"
                Print("${player.Play()} ${player.Title}")
            }
            func Main() {
                Show(A())
                Show(B())
                Show(C())
                Show(D())
                let d: ILoader = D()
                Print("${d.Load()} ${d.Origin}")
                let e: ITitled = E()
                Print(e.Title)
                Show(F())
            }
            """,
            """
            Tape.Play Tape.Title!
            Tape.Play Tape.Title!
            Tape.Play Tape.Title!
            Tape.Play Tape.Title!
            Tape.Load Tape.Origin
            Tape.Title
            Album.Play Album.Title!

            """,
            WithLibrary);

    /// <summary>
    /// The hidden member does not have to be virtual, and may hide another itself. This holds for an interface of the program
    /// too, and for default members.
    /// </summary>
    [Fact]
    public Task MembersThatCannotImplementTheInterface_LeaveItToHiddenOnesThatAreNotVirtual()
        => AssertRunsAsync(
            """
            import System
            interface Own { func Play(): String; var Title: String }
            interface Loader { func Load(): Any = "default"; let Origin: Any }
            class A : BoxedTape(), IPlayer, ILoader, IDefaultPlayer, Own, Loader
            class B : SleevedVinyl(), IPlayer, Own
            class C : CountedTape(), Own
            func Show(player: IPlayer, own: Own) {
                player.Title += "!"
                own.Title += "?"
                Print("${player.Play()} ${player.Title} ${own.Play()} ${own.Title}")
            }
            func Main() {
                let a = A()
                Show(a, a)
                let loader: ILoader = a
                Print("${loader.Load()} ${loader.Origin} ${(a as Loader).Load()} ${(a as Loader).Origin}")
                Print((a as IDefaultPlayer).Play())
                let b = B()
                Show(b, b)
                let c: Own = C()
                Print("${c.Play()} ${c.Title}")
            }
            """,
            """
            CleanTape.Play CleanTape.Title!? CleanTape.Play CleanTape.Title!?
            Tape.Load Tape.Origin Tape.Load Tape.Origin
            CleanTape.Play
            Vinyl.Play Vinyl.Title!? Vinyl.Play Vinyl.Title!?
            Tape.Play Tape.Title

            """,
            WithLibrary);

    /// <summary>
    /// A method that differs in how it passes or returns a reference, or whose type parameter stands for another type, is not
    /// the one of the interface.
    /// </summary>
    [Fact]
    public Task MethodsWithAnotherSignature_LeaveTheInterfaceToTheHiddenOnes()
        => AssertRunsAsync(
            """
            import System
            class A : DoubleDeck(), ISeeker, ICounted
            class B : IntSampler(), IPlayer
            interface Own { func Play(): String }
            class C : IntPressing(), IPlayer, Own
            func Main() {
                let b: IPlayer = B()
                let c: IPlayer = C()
                Print("${Decks.Seek(A())} ${Decks.Count(A())} ${b.Play()} ${c.Play()} ${(c as Own).Play()}")
            }
            """,
            "Deck.Seek 5 Tape.Play Vinyl.Play Vinyl.Play\n",
            WithLibrary);

    /// <summary>
    /// A property that hides another implements the interface with all its accessors or not at all: no object has the getter of
    /// one and the setter of the other. One that fits as it is does implement it.
    /// </summary>
    [Fact]
    public Task PropertiesThatHideOnlyOneAccessor_ImplementAnInterfaceThatNeedsNoOther()
        => AssertRunsAsync(
            """
            import System
            class A : ReadOnlyTape(), ITitled
            class B : SealedTape(), ITitled
            class C : MasterTape(), ITitled
            class D : PressedTape(), ITitled
            func Show(titled: ITitled) { Print(titled.Title) }
            func Main() { Show(A()); Show(B()); Show(C()); Show(D()) }
            """,
            "ReadOnlyTape.Title\nSealedTape.Title\nMasterTape.Title\nPressedTape.Title\n",
            WithLibrary);

    /// <summary>
    /// If the member that hides the other cannot implement the interface member for want of an accessor, because Silk cannot
    /// declare it, or because the bridge would have to name a generic class, the class does not compile.
    /// </summary>
    [Fact]
    public void MembersThatHideOthersButDoNotImplementTheInterface_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : ReadOnlyTape(), IPlayer
            class B : SealedTape(), IPlayer
            class C : BlankTape(), IPlayer
            class D : MasterTape(), IPlayer
            class E : LockedTape(), IPlayer
            class F : PressedTape(), IPlayer
            class G : BlankTape(), ITitled
            class H : ReadOnlyTape(), ITracks
            class I : SealedTape(), IEnding
            class J : RareTape(), IPlayer
            class K : Tape(), ITracks, IEnding
            class L : EngravedTape(), IPlayer
            class M : ObjectLoader(), ILoader
            interface TextLoader : ILoader { override func Load(): String }
            class N : RareTape(), TextLoader
            class O : WornTape(), IPlayer
            class P : DoubleDeck(), ICopier
            class Q : LockedDeck(), ICounted
            class R : StringSampler(), IPlayer
            class S : TornSticker(), IDefaultTitle
            class T : SilentTape(), IPlayer
            class U : GappedTape(), IIndexedTape
            func Main() { }
            """,
            "SILK2198 2:7: 'A' does not implement 'IPlayer.Title: String'",
            "SILK2198 3:7: 'B' does not implement 'IPlayer.Title: String'",
            "SILK2198 4:7: 'C' does not implement 'IPlayer.Title: String'",
            "SILK2198 5:7: 'D' does not implement 'IPlayer.Title: String'",
            "SILK2198 6:7: 'E' does not implement 'IPlayer.Title: String'",
            "SILK2198 7:7: 'F' does not implement 'IPlayer.Title: String'",
            "SILK2198 8:7: 'G' does not implement 'ITitled.Title: String'",
            "SILK2226 9:27: 'H' cannot implement 'ITracks.subscript' because Silk cannot declare indexers yet",
            "SILK2226 10:25: 'I' cannot implement 'IEnding.Ended' because Silk cannot declare events yet",
            "SILK2068 11:23: 'Bootleg.Play' needs generic types, which is not yet supported by the compiler",
            "SILK2198 13:7: 'L' does not implement 'IPlayer.Title: String'",
            "SILK2068 14:27: 'Loader.Load' needs generic types, which is not yet supported by the compiler",
            "SILK2068 16:23: 'Bootleg.Load' needs generic types, which is not yet supported by the compiler",
            "SILK2198 17:7: 'O' does not implement 'IPlayer.Play(): String' and 'IPlayer.Title: String'",
            "SILK2226 18:25: 'P' cannot implement 'ICopier.Copy' because Silk cannot declare generic methods yet",
            "SILK2226 19:25: 'Q' cannot implement 'ICounted.Count' because Silk cannot declare 'ref' returns yet",
            "SILK2068 20:28: 'Sampler.Play' needs generic types, which is not yet supported by the compiler",
            "SILK2198 21:7: 'S' does not implement 'IDefaultTitle.Title: String'",
            "SILK2198 22:7: 'T' does not implement 'IPlayer.Play(): String' and 'IPlayer.Title: String'",
            "SILK2226 23:25: 'U' cannot implement 'IIndexedTape.subscript' because Silk cannot declare indexers yet");

    /// <summary>
    /// A member that Silk cannot declare need not be implemented if it has a body, but .NET would run the hidden one instead.
    /// </summary>
    [Fact]
    public void DefaultMembersThatWouldRunAHiddenOne_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Own : IDefaultExtras
            open class A : SealedTape(), IDefaultExtras
            class B : SealedTape(), Own
            class C : DoubleDeck(), IDefaultExtras
            class D : A()
            class E : Tape(), IDefaultExtras
            class F : ReadOnlyTape(), IDefaultExtras
            class G : CleanTape(), IHiddenPlayer
            class H : MutedTape(), IFirstExtras, ISecondExtras
            func Main() { }
            """,
            "SILK2226 3:30: 'A' cannot implement 'IDefaultExtras.Ended' because Silk cannot declare events yet",
            "SILK2226 4:25: 'B' cannot implement 'IDefaultExtras.Ended' because Silk cannot declare events yet",
            "SILK2226 5:25: 'C' cannot implement 'IDefaultExtras.Copy' because Silk cannot declare generic methods yet",
            "SILK2226 9:24: 'G' cannot implement 'IHiddenPlayer.Play' because it is not accessible",
            "SILK2226 10:38: 'H' cannot implement 'IDefaultExtras.subscript' because Silk cannot declare indexers yet");

    /// <summary>
    /// The default of a member that Silk cannot declare would also run instead of a public member of the base class that is not
    /// virtual and hides nothing, or whose base class has the interface already, although a member of the class wins over it
    /// (rule 4.11). One that C# does not match either leaves the default alone, and so does a class that does not list the
    /// interface again.
    /// </summary>
    [Fact]
    public void DefaultMembersThatWouldRunInsteadOfOneOfTheBaseClass_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Own : IDefaultExtras
            open class A : NumberedReel(), IDefaultExtras
            class B : A()
            class C : EndingReel(), Own
            class D : CopiedReel(), IDefaultExtras
            class E : PlayedReel(), IHiddenPlayer
            class F : SoughtReel(), IDefaultSeeker
            class G : ForeignReel(), IDefaultExtras, IHiddenPlayer, IDefaultSeeker
            class H : LabelledReel(), IDefaultExtras
            class I : LabelledReel()
            class J : BareReel(), IDefaultExtras
            class K : SkippedReel(), IDefaultSeeker
            func Main() { }
            """,
            "SILK2226 3:32: 'A' cannot implement 'IDefaultExtras.subscript' because Silk cannot declare indexers yet",
            "SILK2226 5:25: 'C' cannot implement 'IDefaultExtras.Ended' because Silk cannot declare events yet",
            "SILK2226 6:25: 'D' cannot implement 'IDefaultExtras.Copy' because Silk cannot declare generic methods yet",
            "SILK2226 7:25: 'E' cannot implement 'IHiddenPlayer.Play' because it is not accessible",
            "SILK2226 8:25: 'F' cannot implement 'IDefaultSeeker.Seek' because Silk cannot declare 'ref' parameters yet",
            "SILK2226 10:27: 'H' cannot implement 'IDefaultExtras.subscript' because Silk cannot declare indexers yet");

    /// <summary>
    /// A member that the class implements explicitly (rule 4.10.6) runs instead of the hidden and the hiding one, also where an
    /// interface overrides the member with a more specific type. An explicit one of an interface comes after both.
    /// </summary>
    [Fact]
    public Task ExplicitMembers_ComeBeforeThoseOfTheDotNetBaseClass()
        => AssertRunsAsync(
            """
            import System
            class A : CleanTape(), IPlayer, ILoader {
                override func IPlayer.Play(): String = "A.Play"
                override func ILoader.Load(): String = "A.Load"
                override var ILoader.Origin: Any
                    get() = "A.Origin"
            }
            open class B : CleanTape(), IPlayer { override func IPlayer.Play(): String = "B.Play" }
            class C : B(), IPlayer
            interface TextLoader : ILoader { override func Load(): String }
            class D : CleanTape(), TextLoader { override func TextLoader.Load(): String = "D.Load" }
            interface Given : IDefaultPlayer { override func IDefaultPlayer.Play(): String = "Given.Play" }
            class E : CleanTape(), Given
            func Main() {
                let a = A()
                Print("${(a as IPlayer).Play()} ${(a as IPlayer).Title} ${(a as ILoader).Load()} ${(a as ILoader).Origin} ${a.Play()}")
                let c: IPlayer = C()
                Print("${c.Play()} ${c.Title}")
                let d: TextLoader = D()
                Print("${d.Load()} ${(d as ILoader).Load()} ${d.Origin}")
                let e: IDefaultPlayer = E()
                Print(e.Play())
            }
            """,
            """
            A.Play CleanTape.Title A.Load A.Origin CleanTape.Play
            B.Play CleanTape.Title
            D.Load D.Load Tape.Origin
            CleanTape.Play

            """,
            WithLibrary);

    /// <summary>
    /// A property that a field hides still wins over the default members of the interfaces (rule 4.11).
    /// </summary>
    [Fact]
    public Task PropertyThatAFieldHides_ComesBeforeDefaultMembers()
        => AssertRunsAsync(
            """
            import System
            interface First {
                var Title: String
                    get() = "first"
            }
            interface Second {
                var Title: String
                    get() = "second"
            }
            class A : TornSticker(), First, Second
            func Main() {
                let first: First = A()
                let second: Second = A()
                Print("${first.Title} ${second.Title}")
            }
            """,
            "Sticker.Title Sticker.Title\n",
            WithLibrary);

    /// <summary>
    /// A hidden member does not get the default value of the interface member for a call on the class (rule 4.9.3).
    /// </summary>
    [Fact]
    public void HiddenMembers_DoNotGetTheDefaultValuesOfTheInterface()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Own { func Echo(value: Int = 7): String }
            class A : MuteLoop(), Own
            func Main() {
                let own: Own = A()
                Print(own.Echo())
                A().Echo()
            }
            """,
            "SILK2055 7:9: No overload of 'MuteLoop.Echo' accepts these arguments");

    /// <summary>
    /// The type of a default is inferred from a member that hides another, which the class has instead of the default.
    /// </summary>
    [Fact]
    public Task DefaultInferredFromAMemberThatHidesAnother_HasItsType()
        => AssertRunsAsync(
            """
            import System
            interface Own { func Play() = A().Play(); func Load() = A().Origin }
            class A : CleanTape(), Own
            interface OfStatic { func Play(speed: Int = 1) = B.Play() }
            interface OfHidden { func Play() = B.Play() }
            class B : SharedTape(), OfStatic, OfHidden
            func Main() {
                Print("${A().Play()} ${(A() as Own).Play()} ${(A() as Own).Load()}")
                Print("${(B() as OfStatic).Play()} ${(B() as OfHidden).Play()}")
            }
            """,
            "CleanTape.Play CleanTape.Play CleanTape.Load\nSharedTape.Play Tape.Play\n",
            WithLibrary);

    /// <summary>
    /// The type of the interface member decides which of the hidden ones implements it, or has its default value. A use that
    /// needs to know that cannot give the type.
    /// </summary>
    [Theory]
    [InlineData("interface Own { func Play() = A().Play() }; class A : SecretTape(), Own", "Play")]
    [InlineData("interface Own { func Echo(value: Int = 4) = A().Echo(2) }; class A : ShortLoop(), Own", "Echo")]
    public void DefaultInferredFromAMemberThatItsTypeChooses_NeedsAType(string program, string name)
        => AssertDiagnostics(
            WithLibrary,
            $"import System; {program}; func Main() {{ }}",
            $"SILK2028 1:37: The return type of 'Own.{name}' cannot be inferred because its body depends on it; add a return type annotation");
}
