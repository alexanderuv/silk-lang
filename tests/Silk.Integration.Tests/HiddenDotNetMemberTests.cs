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
    /// So does one with a more specific type, as for an interface of the program.
    /// </summary>
    [Fact]
    public Task MembersThatHideOthersWithAMoreSpecificType_ImplementTheInterface()
        => AssertRunsAsync(
            """
            import System
            interface Loader { func Load(): Any; let Origin: Any }
            class A : CleanTape(), ILoader, Loader
            class B : RemixTape(), ILoader, Loader
            class C : LiveTape(), ILoader, Loader
            class D : DubbedTape(), ILoader, Loader
            func Show(loader: ILoader) {
                let own = loader as Loader
                Print("${loader.Load()} ${loader.Origin} ${own.Load()} ${own.Origin}")
            }
            func Main() { Show(A()); Show(B()); Show(C()); Show(D()) }
            """,
            """
            CleanTape.Load CleanTape.Origin CleanTape.Load CleanTape.Origin
            RemixTape.Load RemixTape.Origin RemixTape.Load RemixTape.Origin
            LiveTape.Load LiveTape.Origin LiveTape.Load LiveTape.Origin
            DubbedTape.Load DubbedTape.Origin DubbedTape.Load DubbedTape.Origin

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
            CleanTape.Load CleanTape.Origin CleanTape.Load CleanTape.Origin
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
            func Main() {
                let b: IPlayer = B()
                Print("${Decks.Seek(A())} ${Decks.Count(A())} ${b.Play()}")
            }
            """,
            "Deck.Seek 5 Tape.Play\n",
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
            class M : RareTape(), ILoader
            interface Loader : ILoader { override func Load(): Any }
            class N : RareTape(), Loader
            class O : WornTape(), IPlayer
            class P : DoubleDeck(), ICopier
            class Q : LockedDeck(), ICounted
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
            "SILK2068 14:23: 'Bootleg.Load' needs generic types, which is not yet supported by the compiler",
            "SILK2068 16:23: 'Bootleg.Load' needs generic types, which is not yet supported by the compiler",
            "SILK2198 17:7: 'O' does not implement 'IPlayer.Play(): String' and 'IPlayer.Title: String'",
            "SILK2226 18:25: 'P' cannot implement 'ICopier.Copy' because Silk cannot declare generic methods yet",
            "SILK2226 19:25: 'Q' cannot implement 'ICounted.Count' because Silk cannot declare 'ref' returns yet");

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
            func Main() { }
            """,
            "SILK2226 3:30: 'A' cannot implement 'IDefaultExtras.Ended' because Silk cannot declare events yet",
            "SILK2226 4:25: 'B' cannot implement 'IDefaultExtras.Ended' because Silk cannot declare events yet",
            "SILK2226 5:25: 'C' cannot implement 'IDefaultExtras.Copy' because Silk cannot declare generic methods yet");
}
