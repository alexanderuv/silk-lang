using System.Diagnostics;
using Silk.Testing;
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
            "SILK2198 17:7: 'O' does not implement 'IPlayer.Play(): String'",
            "SILK2225 17:23: 'O' cannot inherit both 'WornTape.Title' and 'IPlayer.Title' because no return type fits both",
            "SILK2226 18:25: 'P' cannot implement 'ICopier.Copy' because Silk cannot declare generic methods yet",
            "SILK2226 19:25: 'Q' cannot implement 'ICounted.Count' because Silk cannot declare 'ref' returns yet",
            "SILK2068 20:28: 'Sampler.Play' needs generic types, which is not yet supported by the compiler",
            "SILK2198 21:7: 'S' does not implement 'IDefaultTitle.Title: String'",
            "SILK2198 22:7: 'T' does not implement 'IPlayer.Play(): String'",
            "SILK2225 22:25: 'T' cannot inherit both 'SilentTape.Title' and 'IPlayer.Title' because no return type fits both",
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

    /// <summary>
    /// A class keeps what its .NET base class implements, even where that has another public member that fits an interface of Silk
    /// which overrides the member with a more specific type (rule 4.10.3). What does not fit must be implemented again.
    /// </summary>
    [Fact]
    public void ImplementationOfTheDotNetClassThatDoesNotFitAnOverride_IsReported()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            WithLibrary,
            """
            public interface Text : ILoader { override func Load(): String; override let Origin: String }
            public interface Same : Text { override let Origin: String }
            public interface Default : ILoader { override func Load(): String = "default" }
            public open class Plain : NewLoader()
            public open class Lists : NewLoader(), ILoader
            public abstract class LeavesOut : AbstractLoader(), Text
            internal interface Hidden : ILoader { override func Load(): String }
            public abstract class LeavesOutHidden : NewLoader(), Hidden
            """,
            """
            class A : NewLoader(), Text
            class B : AbstractLoader(), Text
            class C : SettableLoader(), Text
            class D : SeparateLoader(), Text
            class E : Plain(), Text
            class F : Lists(), Text
            class G : LeavesOut()
            class H : NewLoader(), Same
            class I : NewLoader(), Default
            class J : LeavesOutHidden()
            open class K : NewLoader(), Default
            class L : K(), Default
            """,
            "SILK2198 1:7: 'A' does not implement 'Text.Load(): String' and 'Text.Origin: String'",
            "SILK2198 2:7: 'B' does not implement 'Text.Load(): String' and 'Text.Origin: String'",
            "SILK2198 3:7: 'C' does not implement 'Text.Origin: String'",
            "SILK2198 4:7: 'D' does not implement 'Text.Load(): String' and 'Text.Origin: String'",
            "SILK2198 5:7: 'E' does not implement 'Text.Load(): String' and 'Text.Origin: String'",
            "SILK2198 6:7: 'F' does not implement 'Text.Load(): String' and 'Text.Origin: String'",
            "SILK2198 7:7: 'G' does not implement 'Text.Load(): String' and 'Text.Origin: String'",
            "SILK2198 8:7: 'H' does not implement 'Same.Origin: String' and 'Text.Load(): String'",
            "SILK2198 9:7: 'I' does not implement 'Default.Load(): String'",
            "SILK2198 10:7: 'J' does not implement 'Hidden.Load(): String'",
            "SILK2198 11:12: 'K' does not implement 'Default.Load(): String'");

    /// <summary>
    /// The same holds for what a class of Silk implements with a member of its .NET base class. If the other public member is a
    /// property with a setter, it does not fit the overridden one either, and that is reported.
    /// </summary>
    [Fact]
    public void ImplementationWithAHiddenMemberThatDoesNotFitAnOverride_IsReported()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            WithLibrary,
            """
            public interface P { func Load(): Any; let Origin: Any }
            public interface P2 : P { override func Load(): String; override let Origin: String }
            public interface Middle : P { override let Origin: System.IComparable }
            public interface Q { let Origin: String }
            public interface Both : P, Q { override let Origin: String }
            public interface Default : P { override func Load(): String = "default" }
            public interface O { let Origin: Any }
            public interface O2 : O { override let Origin: String }
            public open class Virtual : RemixTape(), P
            public abstract class NotVirtual : CleanTape(), P
            public open class Setter : RelabelledTape(), O
            public open class OverridesSetter : Setter() { override var Origin: String = "o" }
            public abstract class LeavesOut : NotVirtual(), P2
            public abstract class LeavesOutSetter : Setter(), O2
            public open class Apart : RedubbedTape(), P
            public open class Apart2 : Apart(), Q
            internal interface Hidden { let Origin: Any }
            internal interface Hidden2 : Hidden { override let Origin: String }
            public open class ListsHidden : RemixTape(), Hidden
            public abstract class LeavesOutHidden : ListsHidden(), Hidden2
            """,
            """
            class A : Virtual(), P2
            class B : NotVirtual(), P2
            class C : Setter(), O2
            class D : OverridesSetter(), O2
            class E : LeavesOut()
            class F : LeavesOutSetter()
            class G : Virtual(), Middle
            class H : Virtual(), Both
            class I : Apart2(), Both
            class J : Virtual(), Default
            open class K : Setter(), O2
            class L : K(), O2
            class M : LeavesOutHidden()
            """,
            "SILK2198 1:7: 'A' does not implement 'P2.Load(): String' and 'P2.Origin: String'",
            "SILK2198 2:7: 'B' does not implement 'P2.Load(): String' and 'P2.Origin: String'",
            "SILK2225 3:21: 'C' cannot inherit both 'RelabelledTape.Origin' and 'O.Origin' because no return type fits both",
            "SILK2225 4:30: 'D' cannot inherit both 'OverridesSetter.Origin' and 'O.Origin' because no return type fits both",
            "SILK2198 5:7: 'E' does not implement 'P2.Load(): String' and 'P2.Origin: String'",
            "SILK2198 6:7: 'F' does not implement 'O.Origin: Any'",
            "SILK2198 7:7: 'G' does not implement 'Middle.Origin: IComparable'",
            "SILK2198 8:7: 'H' does not implement 'Both.Origin: String'",
            "SILK2198 9:7: 'I' does not implement 'Both.Origin: String'",
            "SILK2198 10:7: 'J' does not implement 'Default.Load(): String'",
            "SILK2225 11:26: 'K' cannot inherit both 'RelabelledTape.Origin' and 'O.Origin' because no return type fits both",
            "SILK2198 13:7: 'M' does not implement 'Hidden2.Origin: String'");

    /// <summary>
    /// If what the .NET base class implements fits, the class keeps it, although a call on the class uses the other member.
    /// Otherwise a member of the class itself is for both interfaces.
    /// </summary>
    [Fact]
    public Task ImplementationOfTheDotNetClassBesideAnOverride_RunsForBothInterfaces()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface Text : ILoader { override func Load(): String; override let Origin: String }
            public interface TextOrigin : ILoader { override let Origin: String }
            public interface Same : ILoader { override let Origin: Any; override func Load(): Any }
            public abstract class LeavesOut : AbstractLoader(), Text
            public open class Overrides : NewLoader() { override func Load(): String = "o" }
            """,
            """
            interface TextLoad : ILoader { override func Load(): String }
            class A : ForwardingLoader(), Text
            class B : HiddenForwardingLoader(), Text
            class C : SettableLoader(), TextLoad
            class D : SeparateLoader(), Same
            class E : AbstractLoader(), Text { override let Origin: String = "e"; override func Text.Load(): String = "E" }
            class F : SeparateLoader(), Text { override let Text.Origin: String = "f"; override func Text.Load(): String = "F" }
            class G : SettableLoader(), TextOrigin { override let ILoader.Origin: String = "g" }
            class H : LeavesOut(), Text { override let Origin: String = "h"; override func Text.Load(): String = "H" }
            class I : Overrides(), TextLoad
            func Show(a: ILoader) { Print("${a.Origin} ${a.Load()}") }
            func ShowText(a: Text) { Show(a); Print("${a.Origin} ${a.Load()}") }
            func ShowLoad(a: TextLoad) { Show(a); Print(a.Load()) }
            func Main() {
                ShowText(A())
                ShowText(B())
                Print("${B().Origin} ${B().Load()}")
                ShowLoad(C())
                Show(D())
                ShowText(E())
                Print("${E().Origin} ${E().Load()}")
                ShowText(F())
                Show(G())
                Print((G() as TextOrigin).Origin)
                ShowText(H())
                ShowLoad(I())
            }
            """,
            """
            ForwardingLoader.Origin ForwardingLoader.Load
            ForwardingLoader.Origin ForwardingLoader.Load
            ForwardingLoader.Origin ForwardingLoader.Load
            ForwardingLoader.Origin ForwardingLoader.Load
            HiddenForwardingLoader.Origin HiddenForwardingLoader.Load
            42 SettableLoader.Load
            SettableLoader.Load
            42 43
            e E
            e E
            e AbstractLoader.Load
            f F
            f F
            g SettableLoader.Load
            g
            h H
            h H
            42 o
            o

            """,
            WithLibrary);

    /// <summary>
    /// The same holds for what a class of Silk implements with a member of its .NET base class.
    /// </summary>
    [Fact]
    public Task ImplementationWithAHiddenMemberBesideAnOverride_RunsForBothInterfaces()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { let Origin: Any }
            public interface P2 : P { override let Origin: String }
            public interface Q { func Load(): Any }
            public interface Q2 : Q { override func Load(): String }
            public open class Fits : RedubbedTape(), P, Q
            public open class FitsBesideSetter : RelabelledDub(), P
            public abstract class AbstractFits : RelabelledDub(), P
            public open class DoesNotFit : RemixTape(), P, Q
            public open class Setter : RelabelledTape(), P
            public open class Overrides : DoesNotFit() { override let Origin: String = "o"; override func Load(): String = "O" }
            public abstract class LeavesOut : DoesNotFit(), P2, Q2
            """,
            """
            class A : Fits(), P2, Q2
            class B : FitsBesideSetter(), P2
            class C : AbstractFits(), P2
            class D : DoesNotFit(), P2, Q2 { override let Origin: String = "d"; override func Q2.Load(): String = "D" }
            class E : Setter(), P2 { override let P2.Origin: String = "e" }
            class F : LeavesOut() { override let Origin: String = "f"; override func Load(): String = "F" }
            class G : LeavesOut(), P2, Q2 { override let P2.Origin: String = "g"; override func Q2.Load(): String = "G" }
            class H : Overrides(), P2, Q2
            func Show(a: P2) { Print("${(a as P).Origin} ${a.Origin}") }
            func ShowLoad(a: Q2) { Print("${(a as Q).Load()} ${a.Load()}") }
            func Main() {
                Show(A())
                ShowLoad(A())
                Print("${A().Origin} ${A().Load()}")
                Show(B())
                Show(C())
                Show(D())
                ShowLoad(D())
                Print("${D().Origin} ${D().Load()}")
                Show(E())
                Print(E().Origin)
                Show(F())
                ShowLoad(F())
                Show(G())
                ShowLoad(G())
                Print("${G().Origin} ${G().Load()}")
                Show(H())
                ShowLoad(H())
            }
            """,
            """
            DubbedTape.Origin DubbedTape.Origin
            DubbedTape.Load DubbedTape.Load
            RedubbedTape.Origin RedubbedTape.Load
            DubbedTape.Origin DubbedTape.Origin
            DubbedTape.Origin DubbedTape.Origin
            d d
            D D
            d RemixTape.Load
            e e
            RelabelledTape.Origin
            f f
            F F
            g g
            G G
            RemixTape.Origin RemixTape.Load
            o o
            O O

            """,
            WithLibrary);

    /// <summary>
    /// A class of Silk that overrides a member of C# has the closest one, which comes before the member that the overridden one
    /// hides, although only that has exactly the type of the interface member. So a subclass that lists the interface runs the
    /// override, also with other classes between the two and for an interface of C#.
    /// </summary>
    [Fact]
    public Task OverrideOfAMemberThatHidesAnother_ImplementsTheInterfaceOfASubclass()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { let Origin: Any; func Load(): Any }
            public interface P2 : P { override let Origin: String; override func Load(): String }
            public open class K : RemixTape() { override let Origin: String = "k"; override func Load(): String = "K" }
            public open class Below : K()
            public open class Again : Below() { override let Origin: String = "again"; override func Load(): String = "Again" }
            public abstract class Abstract : K()
            public open class Lists : K(), P
            """,
            """
            class A : K(), P
            class B : Below(), P
            class C : Again(), P
            class D : Abstract(), P
            open class Between : K()
            class E : Between(), P
            class F : K(), P2
            class G : K(), ILoader
            class H : Lists(), P2
            class I : K(), P { override let Origin: String = "i"; override func Load(): String = "I" }
            func Show(a: P) { Print("${a.Origin} ${a.Load()}") }
            func Main() {
                Show(A())
                Show(B())
                Show(C())
                Show(D())
                Show(E())
                Show(F())
                let f: P2 = F()
                Print("${f.Origin} ${f.Load()}")
                let g: ILoader = G()
                Print("${g.Origin} ${g.Load()}")
                Show(Lists())
                Show(H())
                Show(I())
            }
            """,
            """
            k K
            k K
            again Again
            k K
            k K
            k K
            k K
            k K
            k K
            k K
            i I

            """,
            WithLibrary);

    /// <summary>
    /// The override also comes first if it does not fit the interface member or is not <c>public</c>, and the hidden member would
    /// implement that. So a class that is not abstract must implement the interface member itself (rule 4.11).
    /// </summary>
    [Theory]
    [InlineData("class A : Fixed(), P", "SILK2225 1:20: 'A' cannot inherit both 'Fixed.Origin' and 'P.Origin' because no return type fits both")]
    [InlineData("class A : Fixed(), Q", "SILK2225 1:20: 'A' cannot inherit both 'Fixed.Load' and 'Q.Load' because no return type fits both")]
    [InlineData("class A : Fixed(), System.ILoader { override let ILoader.Origin: Any = 1 }", "SILK2225 1:20: 'A' cannot inherit both 'Fixed.Load' and 'ILoader.Load' because no return type fits both")]
    [InlineData("class A : Settable(), P", "SILK2225 1:23: 'A' cannot inherit both 'Settable.Origin' and 'P.Origin' because no return type fits both")]
    [InlineData("class A : Secret(), R", "SILK2340 1:21: 'Secret.Play' cannot implement 'R.Play' because it is protected; implement it explicitly, as 'override func R.Play'")]
    [InlineData("class A : BelowSecret(), R", "SILK2340 1:26: 'Secret.Play' cannot implement 'R.Play' because it is protected; implement it explicitly, as 'override func R.Play'")]
    [InlineData("class A : Secret(), WithDefault", "SILK2340 1:21: 'Secret.Play' cannot implement 'WithDefault.Play' because it is protected; implement it explicitly, as 'override func WithDefault.Play'")]
    [InlineData("class A : Secret(), System.IPlayer", "SILK2340 1:21: 'Secret.Play' cannot implement 'IPlayer.Play' because it is protected; implement it explicitly, as 'override func IPlayer.Play'")]
    [InlineData("class A : Secret(), System.IDefaultPlayer", "SILK2340 1:21: 'Secret.Play' cannot implement 'IDefaultPlayer.Play' because it is protected; implement it explicitly, as 'override func IDefaultPlayer.Play'")]
    [InlineData("class A : KeepsHidden(), R, R2", "SILK2340 1:29: 'KeepsHidden.Play' cannot implement 'R2.Play' because it is protected; implement it explicitly, as 'override func R2.Play'")]
    public void OverrideThatCannotImplementTheInterfaceOfASubclass_IsReportedAlthoughAHiddenMemberCould(string program, string error)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(WithLibrary, LibraryWithOverridesThatDoNotImplement, program, error);

    /// <summary>
    /// A class whose base class already implements the interface with a hidden member keeps that. Its own member of the name is
    /// then sound although it could not implement the interface, so calls of the name mean it as usual.
    /// </summary>
    [Fact]
    public Task CallOfAMemberBesideTheHiddenOneThatABaseClassKeeps_MeansTheMember()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface R { func Play(): String }
            public open class Hidden : System.SecretTape(), R
            """,
            """
            open class K : Hidden() {
                protected override func Play(): String = "secret"
                func Play(s: String): String = s
                func T() = "${self.Play()} ${Play()} ${super.Play()} ${self.Play("a")} ${Play("b")}"
            }
            class Below : K() { func U() = "${self.Play()} ${Play()} ${super.Play()} ${super.Play("c")}" }
            func Main() {
                Print(K().T())
                Print(Below().U())
                Print("${K().Play("d")} ${Below().Play("e")} ${(K() as R).Play()}")
            }
            """,
            "secret secret SecretTape.Play a b\nsecret secret secret c\nd e Tape.Play\n",
            WithLibrary);

    /// <summary>
    /// An abstract class that lists the interface leaves the member to its subclasses then, whether they list the interface or
    /// not. So it does where the override lacks a setter, or has one that is not <c>public</c>.
    /// </summary>
    [Theory]
    [InlineData("class A : LeavesSecret()", "SILK2340 1:7: 'Secret.Play' cannot implement 'R.Play' because it is protected; list 'R' and implement it explicitly, as 'override func R.Play'")]
    [InlineData("class A : LeavesSecret(), R", "SILK2340 1:27: 'Secret.Play' cannot implement 'R.Play' because it is protected; implement it explicitly, as 'override func R.Play'")]
    [InlineData("class A : LeavesSecretDefault()", "SILK2340 1:7: 'LeavesSecretDefault.Play' cannot implement 'IDefaultPlayer.Play' because it is protected; list 'IDefaultPlayer' and implement it explicitly, as 'override func IDefaultPlayer.Play'")]
    [InlineData("class A : LeavesSecretDefault(), System.IDefaultPlayer", "SILK2340 1:34: 'LeavesSecretDefault.Play' cannot implement 'IDefaultPlayer.Play' because it is protected; implement it explicitly, as 'override func IDefaultPlayer.Play'")]
    [InlineData("class A : LeavesFixed()", "SILK2198 1:7: 'A' does not implement 'Q.Load(): Any'")]
    [InlineData("class A : LeavesFixedOfDotNet()", "SILK2198 1:7: 'A' does not implement 'ILoader.Load(): Any'")]
    [InlineData("class A : LeavesReadOnly()", "SILK2198 1:7: 'A' does not implement 'V.Title: String'")]
    [InlineData("class A : LeavesProtectedSetter()", "SILK2198 1:7: 'A' does not implement 'V.Title: String'")]
    public void OverrideThatCannotImplementTheInterfaceOfAnAbstractClass_IsReportedInASubclass(string program, string error)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(WithLibrary, LibraryWithOverridesThatDoNotImplement, program, error);

    /// <summary>
    /// With an explicit implementation there is no error. An abstract class can also leave the member to its subclasses. A
    /// class whose base class implements the interface with a hidden member keeps that.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationBesideAnOverrideThatCannotImplementTheInterface_Runs()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            LibraryWithOverridesThatDoNotImplement,
            """
            class A : Fixed(), P, Q { override let P.Origin: Any = "a"; override func Q.Load(): Any = "A" }
            class B : Secret(), R { override func R.Play(): String = "B" }
            abstract class Leaves : Secret(), R
            class C : Leaves(), R { override func R.Play(): String = "C" }
            class D : LeavesSecret(), R { override func R.Play(): String = "D" }
            class E : LeavesFixed(), Q { override func Q.Load(): Any = "E" }
            class F : KeepsHidden(), R
            func Main() {
                let a = A()
                Print("${(a as P).Origin} ${(a as Q).Load()} ${a.Origin} ${a.Load()}")
                Print("${(B() as R).Play()} ${(C() as R).Play()} ${(D() as R).Play()} ${(E() as Q).Load()} ${(F() as R).Play()}")
            }
            """,
            """
            a A 1 2
            B C D E Tape.Play

            """,
            WithLibrary);

    /// <summary>
    /// An explicit default in an interface runs beside an override that cannot implement the interface member (rule 4.11), and
    /// not the hidden member, also below an abstract class of a library that has one of the interfaces.
    /// </summary>
    [Fact]
    public Task ExplicitDefaultBesideAnOverrideThatCannotImplementTheInterface_Runs()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            LibraryWithOverridesThatDoNotImplement + """

            public interface DefaultQ : Q { override func Q.Load(): Any = "Q" }
            public interface DefaultR : R { override func R.Play(): String = "R" }
            public interface DefaultPlayer : System.IDefaultPlayer { override func IDefaultPlayer.Play(): String = "player" }
            public abstract class FixedWithDefault : Fixed(), DefaultQ
            public abstract class SecretWithDefault : Secret(), DefaultR
            public abstract class LeavesSecretWithDefault : LeavesSecret(), DefaultR
            public abstract class PlayerWithDefault : Secret(), DefaultPlayer
            """,
            """
            class A : LeavesFixed(), DefaultQ
            class B : FixedWithDefault()
            class C : LeavesSecret(), DefaultR
            class D : SecretWithDefault()
            class E : SecretWithDefault(), R
            class F : LeavesSecretWithDefault()
            class G : LeavesSecretDefault(), DefaultPlayer
            class H : PlayerWithDefault()
            func Main() {
                Print("${(A() as Q).Load()} ${(B() as Q).Load()}")
                Print("${(C() as R).Play()} ${(D() as R).Play()} ${(E() as R).Play()} ${(F() as R).Play()}")
                Print("${(G() as IDefaultPlayer).Play()} ${(H() as IDefaultPlayer).Play()}")
            }
            """,
            """
            Q Q
            R R R R
            player player

            """,
            WithLibrary);

    /// <summary>
    /// A use from outside passes over a <c>protected</c> override, which replaces only the <c>protected</c> member that it
    /// overrides, and not the <c>public</c> one which that hides (rule 4.5.7). Other classes can be between them, and the use
    /// can be in a class that has the same base class.
    /// </summary>
    [Fact]
    public Task ProtectedOverrideOfAMemberThatHidesAPublicOne_IsPassedOverFromOutside()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public open class K : HushedTape() {
                protected override var Title: String = "k"
                protected override func Play(): String = "K"
            }
            public open class Below : K()
            public open class Again : Below() {
                protected override var Title: String = "again"
                protected override func Play(): String = "Again, ${super.Play()}"
                func Inside(): String = "${Title} ${self.Title} ${Play()} ${self.Play()}"
            }
            public open class OfOverride : MuffledTape() {
                protected override var Title: String = "of override"
                protected override func Play(): String = "OfOverride, ${super.Play()}"
                func Inside(): String = "${Title} ${Play()}"
            }
            """,
            """
            class Sibling : HushedTape() {
                func Show(k: K): String = "${k.Title} ${k.Play()}"
            }
            class Last : Again() {
                func Show(k: K, last: Last): String = "${k.Play()} ${last.Play()} ${super.Play()} ${Title}"
            }
            func Main() {
                Print("${K().Title} ${K().Play()}")
                Print("${Below().Title} ${Below().Play()}")
                Print("${Again().Title} ${Again().Play()}")
                Print("${OfOverride().Title} ${OfOverride().Play()}")
                Print(Sibling().Show(K()))
                Print(Last().Show(K(), Last()))
                Print(Again().Inside())
                Print(OfOverride().Inside())
                let k = Again()
                k.Title = "changed"
                k.Title += "!"
                Print("${k.Title} ${(k as Tape).Title} ${k.Inside()}")
            }
            """,
            """
            Tape.Title Tape.Play
            Tape.Title Tape.Play
            Tape.Title Tape.Play
            Tape.Title Tape.Play
            Tape.Title Tape.Play
            Tape.Play Again, K Again, K again
            again again Again, K Again, K
            of override OfOverride, MuffledTape.Play
            changed! changed! again again Again, K Again, K

            """,
            WithLibrary);

    /// <summary>
    /// A base class can use the <c>protected</c> member of C# on an object of a subclass, whose override it cannot use itself
    /// but which then runs (rule 4.5.6).
    /// </summary>
    [Fact]
    public Task ProtectedOverrideOfAMemberThatHidesAPublicOne_RunsForItsBaseClass()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public open class A : HushedTape() {
                func Show(b: B, c: C): String = "${b.Title} ${b.Play()} ${c.Play()}"
                func Change(b: B) { b.Title = "changed" }
            }
            public open class B : A() {
                protected override var Title: String = "b"
                protected override func Play(): String = "B"
                func ShowC(c: C): String = c.Play()
            }
            public open class C : B() { protected override func Play(): String = "C" }
            """,
            """
            func Main() {
                let b = B()
                Print(A().Show(b, C()))
                A().Change(b)
                Print(A().Show(b, C()))
                Print(b.ShowC(C()))
            }
            """,
            """
            b B C
            changed B C
            C

            """,
            WithLibrary);

    /// <summary>
    /// A <c>protected</c> member that a C# class overrides hides a <c>public</c> one, which that override leaves as it is. So the
    /// <c>public</c> one implements the interface of a subclass (rule 4.10.3), and comes before a default.
    /// </summary>
    [Fact]
    public Task MemberBehindAProtectedOverrideOfDotNet_ImplementsAnInterface()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { func Play(): String }
            public interface WithDefault { func Play(): String = "default" }
            public abstract class Abstract : MuffledTape(), P
            public open class Lists : MuffledTape(), P
            """,
            """
            class A : MuffledTape(), P
            class B : MuffledTape(), WithDefault
            class C : Abstract()
            class D : MuffledTape(), IPlayer
            func Main() {
                Print("${(A() as P).Play()} ${(B() as WithDefault).Play()} ${(C() as P).Play()}")
                Print("${(D() as IPlayer).Play()} ${(D() as IPlayer).Title} ${(Lists() as P).Play()}")
            }
            """,
            """
            Tape.Play Tape.Play Tape.Play
            Tape.Play Tape.Title Tape.Play

            """,
            WithLibrary);

    /// <summary>
    /// A hidden member stays a candidate at its own level, but a call leaves it out where the override of the one that hides it
    /// fits, with the parameter names of the override (rule 4.17.6). It is chosen over a less specific overload beside it.
    /// </summary>
    [Fact]
    public Task OverrideOfAMemberThatHidesAnother_LeavesTheHiddenOneToCallsThatDoNotFitIt()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public open class K : ShortEcho() {
                override func Echo(times: Int): String = "K.Echo ${times}"
                override func Fade(from: Int, to: Int): String = "K.Fade ${from} ${to}"
                protected override func Hush(times: Int): String = "K.Hush ${times}"
            }
            public open class Again : K() { override func Echo(count: Int): String = "Again.Echo ${count}" }
            public open class OfOverride : MuffledEcho() {
                protected override func Hush(times: Int): String = "OfOverride.Hush ${times}"
                func Show(): String = "${Hush(times: 9)}, ${Hush(value: 10)}"
            }
            """,
            """
            class Last : Again() {
                func Show(): String = "${Echo(count: 1)}, ${Echo(value: 2)}, ${super.Echo(count: 3)}, ${super.Echo(value: 4)}, ${super.Fade(5)}"
                func ShowHushed(): String = "${Hush(6)}, ${Hush(times: 7)}, ${Hush(value: 8)}"
            }
            func Main() {
                Print("${K().Echo(1)}, ${K().Echo(times: 2)}, ${K().Echo(value: 3)}")
                Print("${K().Fade(1)}, ${K().Fade(1, 2)}")
                Print("${K().Hush(1)}, ${K().Hush(value: 2)}")
                Print(Last().Show())
                Print(Last().ShowHushed())
                Print(OfOverride().Show())
            }
            """,
            """
            K.Echo 1, K.Echo 2, LongEcho.Echo 3
            LongEcho.Fade 1 59, K.Fade 1 2
            LongEcho.Hush 1, LongEcho.Hush 2
            Again.Echo 1, LongEcho.Echo 2, Again.Echo 3, LongEcho.Echo 4, LongEcho.Fade 5 59
            K.Hush 6, K.Hush 7, LongEcho.Hush 8
            OfOverride.Hush 9, LongEcho.Hush 10

            """,
            WithLibrary);

    /// <summary>
    /// The use is an error if it can use no member of the name, or only one that the override hides but fits.
    /// </summary>
    [Theory]
    [InlineData("K().Build(\"a\")", "SILK2066 1:18: 'Build' is protected and cannot be used here")]
    [InlineData("Print(K().Level)", "SILK2066 1:24: 'Level' is protected and cannot be used here")]
    [InlineData("Echoes().Hush(times: 1)", "SILK2047 1:28: 'LongEcho.Hush' has no parameter named 'times'")]
    [InlineData("Echoes.Count(1)", "SILK2067 1:21: 'Echoes.Count' is not static; use it through a value of type 'Echoes'")]
    public void UseThatOnlyAnOverrideWouldFit_IsReported(string use, string error)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            WithLibrary,
            """
            public open class K : System.Workshop("k") {
                protected override var Level: Int = 2
                protected override func Build(what: String): String = "K"
            }
            public open class Echoes : System.ShortEcho() {
                override func Count(times: Int): String = "Echoes"
                protected override func Hush(times: Int): String = "Echoes"
            }
            """,
            $"func Use() {{ {use} }}",
            error);

    private const string LibraryWithOverridesThatDoNotImplement = """
        public interface P { let Origin: Any }
        public interface Q { func Load(): Any }
        public interface R { func Play(): String }
        public interface WithDefault { func Play(): String = "default" }
        public open class Fixed : System.NumberedRemix() { override let Origin: Int = 1; override func Load(): Int = 2 }
        public open class Settable : System.RelabelledTape() { override var Origin: String = "s" }
        public open class Secret : System.SecretTape() { protected override func Play(): String = "secret" }
        public open class BelowSecret : Secret()
        public interface R2 { func Play(): String }
        public open class Hidden : System.SecretTape(), R
        public open class KeepsHidden : Hidden() { protected override func Play(): String = "secret" }
        public abstract class LeavesSecret : Secret(), R
        public abstract class LeavesSecretDefault : System.SecretTape(), System.IDefaultPlayer { protected override func Play(): String = "secret" }
        public abstract class LeavesFixed : Fixed(), Q
        public abstract class LeavesFixedOfDotNet : Fixed(), System.ILoader { override let ILoader.Origin: Any = 1 }
        public interface V { var Title: String }
        public open class ReadOnly : System.SealedTape() { override let Title: String = "r" }
        public abstract class LeavesReadOnly : ReadOnly(), V
        public open class ProtectedSetter : System.MasterTape() { override var Title: String = "p" }
        public abstract class LeavesProtectedSetter : ProtectedSetter(), V
        """;

    /// <summary>
    /// An abstract class can leave out an override because a base class implements the overridden member with a hidden one. A
    /// subclass in another assembly that cannot name the interfaces overrides the member that the class has, which then runs for
    /// both.
    /// </summary>
    [Fact]
    public Task OverrideBelowAnAbstractClassThatKeepsAHiddenMember_RunsForInterfacesThatTheProgramCannotUse()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            internal interface P { func Load(): Any }
            internal interface Middle : P { override func Load(): IComparable }
            internal interface P2 : Middle { override func Load(): String }
            internal interface Q { let Origin: Any }
            internal interface Q2 : Q { override let Origin: String }
            public open class Sortable : SortableTape(), P
            public open class Fitting : RemixTape(), P, Q
            public abstract class LeavesOut : Sortable(), P2
            public abstract class LeavesOutMiddle : Sortable(), Middle
            public abstract class LeavesOutFitting : Fitting(), P2, Q2
            public abstract class LeavesOutAgain : LeavesOutFitting()
            public open class Shows {
                func Show(a: LeavesOut) { Print("${(a as P).Load()} ${(a as Middle).Load()} ${(a as P2).Load().Length}") }
                func Show(a: LeavesOutMiddle) { Print("${(a as P).Load()} ${(a as Middle).Load()}") }
                func Show(a: LeavesOutFitting) { Print("${(a as P).Load()} ${(a as P2).Load().Length} ${(a as Q).Origin} ${(a as Q2).Origin.Length}") }
            }
            """,
            """
            class A : LeavesOut() { override func Load(): String = "A" }
            class B : LeavesOutMiddle() { override func Load(): IComparable = "B" }
            class C : LeavesOutFitting() { override let Origin: String = "c"; override func Load(): String = "C" }
            class D : LeavesOutAgain() { override let Origin: String = "d"; override func Load(): String = "D" }
            func Main() {
                let shows = Shows()
                shows.Show(A())
                shows.Show(B())
                shows.Show(C())
                shows.Show(D())
            }
            """,
            """
            A A 1
            B B
            C 1 c 1
            D 1 d 1

            """,
            WithLibrary);

    /// <summary>
    /// A subclass is reported once for what an abstract class of a library leaves out, by the name of the interface member, whether
    /// or not the abstract class has an abstract member for it.
    /// </summary>
    [Fact]
    public void MemberThatAnAbstractClassOfALibraryLeavesOut_IsReportedOnce()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            WithLibrary,
            """
            public interface Text : ILoader { override let Origin: String }
            public abstract class LeavesOut : Loader(), Text
            public interface P { let Origin: Any }
            public interface P2 : P { override let Origin: String }
            public open class Implements : Tape(), P
            public abstract class LeavesOutAgain : Implements(), P2
            public abstract class Hiding : CountedTape(), P2
            """,
            "class A : LeavesOut(); class B : LeavesOutAgain(); class C : Hiding()",
            "SILK2198 1:7: 'A' does not implement 'Text.Origin: String'",
            "SILK2198 1:30: 'B' does not implement 'P2.Origin: String'",
            "SILK2198 1:58: 'C' does not implement 'P2.Origin: String'");

    /// <summary>
    /// A member of the subclass that has an error may be meant for an interface that the program cannot use, so nothing else is
    /// reported for that. One that is unrelated does not implement it.
    /// </summary>
    [Fact]
    public void MemberWithAnErrorBelowAnAbstractClassThatKeepsAHiddenMember_IsReportedOnce()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            WithLibrary,
            """
            internal interface P { func Load(): Any }
            internal interface P2 : P { override func Load(): String }
            public open class Implements : RemixTape(), P
            public abstract class LeavesOut : Implements(), P2
            internal interface Q { let Origin: Any }
            internal interface Q2 : Q { override let Origin: String }
            public open class ImplementsProperty : RemixTape(), Q
            public abstract class LeavesOutProperty : ImplementsProperty(), Q2
            public abstract class LeavesOutOther : RelabelledTape(), Q2
            """,
            """
            class A : LeavesOut() { override func Load(): Int = 1 }
            class B : LeavesOut() { override func Load(a: Int): String = "b" }
            class C : LeavesOut() { func Load(a: Nope): String = "c" }
            class D : LeavesOut() { let Load: String = "d" }
            class E : LeavesOut() { func Load(a: Int): String = "e" }
            abstract class Middle : LeavesOut() { override func Load(): Any = "m" }
            class F : Middle()
            class G : LeavesOutProperty() { override let Origin: IComparable = "g" }
            class H : LeavesOut() { class Load }
            class I : LeavesOutOther() { override let Origin: String = "i" }
            class J : LeavesOut() { override func Load(): }
            """,
            "SILK2126 1:47: 'Load' returns 'Int', but 'RemixTape.Load' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2125 2:39: 'Load(Int)' overrides nothing; 'RemixTape' declares 'Load()'",
            "SILK2014 3:38: The type 'Nope' could not be found",
            "SILK2129 4:29: 'Load' would hide the inherited method 'RemixTape.Load'",
            "SILK2198 5:7: 'E' does not implement 'P2.Load(): String'",
            "SILK2126 6:61: 'Load' returns 'Any', but 'RemixTape.Load' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2126 8:54: 'Origin' returns 'IComparable', but 'RemixTape.Origin' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2129 9:31: 'Load' would hide the inherited method 'RemixTape.Load'",
            "SILK2211 10:43: Property 'Origin' must be declared with 'var' because 'RelabelledTape.Origin' has a setter",
            "SILK1003 11:47: Expected type, got '}'");

    /// <summary>
    /// No bridge can call a method of a generic .NET class yet, also when it hides the one that a class keeps. The abstract class
    /// then has an abstract member.
    /// </summary>
    [Fact]
    public Task MethodOfAGenericClassThatHidesAKeptOne_LeavesTheMemberToSubclasses()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { func Load(): Any }
            public interface P2 : P { override func Load(): String }
            public open class Implements : TextTape(), P
            public abstract class LeavesOut : Implements(), P2
            """,
            """
            class A : LeavesOut(), P2 { override func P2.Load(): String = "a" }
            func Main() { Print("${(Implements() as P).Load()} ${(A() as P).Load()} ${(A() as P2).Load()}") }
            """,
            "Tape.Load a a\n",
            WithLibrary);

    /// <summary>
    /// What a class keeps is looked up once for each of its base classes and their interfaces, however deep they are.
    /// </summary>
    [Fact]
    public async Task KeptImplementationBelowManyClasses_IsFoundInAReasonableTime()
    {
        const int Depth = 24;
        var types = Enumerable.Range(2, Depth - 1).Select(static i => $$"""
            interface P{{i}} : P{{i - 1}} { override let Origin: Any; override func Load(): Any }
            open class K{{i}} : K{{i - 1}}(), P{{i}}
            """);
        var time = Stopwatch.StartNew();
        var result = await RunAsync(
            $$"""
            interface P1 { let Origin: Any; func Load(): Any }
            open class K1 : RemixTape(), P1
            {{string.Join('\n', types)}}
            func Main() { let last: P1 = K{{Depth}}(); Print("${last.Origin} ${last.Load()}") }
            """,
            inspectAssembly: _ => time.Stop(),
            options: WithLibrary);
        Assert.Equal("Tape.Origin Tape.Load\n", result.Output);
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }
}
