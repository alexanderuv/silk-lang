using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The bodies that a C# interface gives to members of the interfaces it extends, which settle the conflicts of these with other
/// members as an explicit implementation in Silk does (rules 4.10.6 and 10.5.4).
/// </summary>
public sealed class DotNetInterfaceBodyTests
{
    /// <summary>
    /// Types that differ by boxing, that do not fit together or that are the same are no conflict, in a class, a struct and an
    /// interface.
    /// </summary>
    [Fact]
    public Task Bodies_SettleTheConflictsOfInheritedMembers()
        => AssertRunsAsync(
            """
            import System
            class User : IUserRecord { override let Id: Int = 7 }
            struct Inferred : IUserRecord { override let Id = 8 }
            class Cell : INumberCell { override var Value: Int = 1 }
            class Mixed : IMixedSource
            struct MixedValue : IMixedSource
            interface Extends : IMixedSource
            class Extended : Extends
            class Written : IWrittenSource
            class Half : IHalfSource { override func Read(): String = "half" }
            func Show(row: IRecord) { Print("${row.Id} ${row.Show()}") }
            func Read(source: IMixedSource) { Print("${(source as INumberSource).Read()} ${(source as ITextSource).Read()}") }
            func Main() {
                Show(User()); Show(Inferred()); Print("${User().Id} ${User().Show()}")
                let cell = Cell()
                (cell as ICell).Value = 5
                Print("${cell.Value} ${(cell as ICell).Value}")
                Read(Mixed()); Read(MixedValue()); Read(Extended())
                Print("${(Written() as ITextSource).Read()} ${(Written() as INoteSource).Read()}")
                Print("${(Half() as INumberSource).Read()} ${(Half() as ITextSource).Read()} ${Half().Read()}")
            }
            """,
            """
            7 row 7
            8 row 8
            7 row 7
            5 5
            1 text
            1 text
            1 text
            text note
            1 half half

            """,
            WithLibrary);

    /// <summary>
    /// A type can still implement the members, also one that inherits them. A member that does not fit one of them leaves the
    /// body as it is.
    /// </summary>
    [Fact]
    public Task MemberWithABody_CanBeImplementedAgain()
        => AssertRunsAsync(
            """
            import System
            class Number : IMixedSource { override func Read(): Int = 5 }
            class Text : IMixedSource { override func Read(): String = "own" }
            class Both : IMixedSource { override func INumberSource.Read(): Int = 6; override func Read(): String = "own" }
            class Apart : IMixedSource { func Read(): Bool = true }
            class Same : IWrittenSource { override func Read(): String = "same" }
            interface Overrides : IMixedSource { override func Read(): Int = 9 }
            class Inherits : Overrides
            open class Base : IMixedSource
            class Derived : Base() { override func Read(): Int = 4 }
            class Row : IUserRecord { override let Id: Int = 1; override let IRecord.Id: Any = "explicit" }
            func Read(source: IMixedSource): String = "${(source as INumberSource).Read()} ${(source as ITextSource).Read()}"
            func Main() {
                Print("${Read(Number())}, ${Read(Text())}, ${Read(Both())}, ${Read(Apart())} ${Apart().Read()}")
                Print("${(Same() as ITextSource).Read()} ${(Same() as INoteSource).Read()}")
                Print("${Read(Inherits())} ${Inherits().Read()}, ${Read(Derived())}")
                Print("${(Row() as IRecord).Id} ${Row().Id}")
            }
            """,
            """
            5 text, 1 own, 6 own, 1 text true
            same same
            9 text 9, 4 text
            explicit 1

            """,
            WithLibrary);

    private const string JoinedAgain = """
        import System
        interface Joins : ITextSource, INoteSource { override func Read(): String }
        interface JoinsBodies : IWrittenSource { override func Read() = "default" }
        interface IText { func Read(): String }
        interface JoinsText : ITextSource, IText { override func Read(): String }
        open class Written : IWrittenSource
        open class One : Written(), ITextSource { override func ITextSource.Read() = "one" }
        open class Two : One(), INoteSource { override func INoteSource.Read() = "two" }
        open class Apart : ITextSource, IText { override func ITextSource.Read() = "text"; override func IText.Read() = "own" }
        """;

    /// <summary>
    /// Where an interface of the program joins the members again, the body is a default like any other: one implementation in a
    /// base class is for all of them, and several must be replaced by one, which leaves the body of another member as it is.
    /// </summary>
    [Fact]
    public Task MembersWithABody_HaveOneImplementationWhereTheProgramJoinsThem()
        => AssertRunsAsync(
            $$"""
            {{JoinedAgain}}
            class Default : Written(), JoinsBodies
            class KeepsOne : One(), Joins
            class KeepsOneOfBodies : One(), JoinsBodies
            class Again : Two(), Joins { override func Joins.Read() = "again" }
            abstract class Leaves : Two(), JoinsBodies
            class Below : Leaves(), JoinsBodies { override func Read() = "below" }
            class Mixed : Apart(), JoinsText, IMixedSource { override func Read(): String = "mixed" }
            abstract class ForNumber : Apart(), JoinsText, IMixedSource { override func Read(): Int = 6 }
            class BelowNumber : ForNumber(), JoinsText { override func JoinsText.Read() = "joined" }
            func Read(source: ITextSource, note: INoteSource) { Print("${source.Read()} ${note.Read()}") }
            func Main() {
                Read(Default(), Default())
                Read(KeepsOne(), KeepsOne())
                Read(KeepsOneOfBodies(), KeepsOneOfBodies())
                Read(Again(), Again())
                Read(Below(), Below())
                Print("${(Mixed() as ITextSource).Read()} ${(Mixed() as IText).Read()} ${(Mixed() as INumberSource).Read()}")
                let number = BelowNumber()
                Print("${(number as ITextSource).Read()} ${(number as IText).Read()} ${(number as INumberSource).Read()} ${number.Read()}")
            }
            """,
            """
            default default
            one one
            one one
            again again
            below below
            mixed mixed 1
            joined joined 6 6

            """,
            WithLibrary);

    /// <summary>
    /// Base classes that implement the members apart leave the joined one to the class, whatever bodies there are.
    /// </summary>
    [Theory]
    [InlineData("class C : Two(), Joins", "Joins")]
    [InlineData("class C : Two(), JoinsBodies", "JoinsBodies")]
    [InlineData("class C : Apart(), JoinsText, IMixedSource", "JoinsText")]
    public void MembersWithABodyThatBaseClassesImplementApart_MustBeImplementedAgain(string type, string joining)
        => AssertDiagnostics(
            WithLibrary, $"{JoinedAgain}\n{type}\nfunc Main() {{ }}", $"SILK2198 10:7: 'C' does not implement '{joining}.Read(): String'");

    /// <summary>
    /// Several bodies are no conflict for a member that base classes implement apart, because the subclass that joins them must
    /// implement it anyway.
    /// </summary>
    [Fact]
    public Task SeveralBodiesForAMemberThatBaseClassesImplementApart_AreNoConflict()
        => AssertRunsAsync(
            """
            import System
            interface IKeyed { let Id: Any }
            interface Joins : IRecord, IKeyed { override let Id: Any }
            open class First : IRecord { override let IRecord.Id: Any = "first" }
            open class Second : First(), IKeyed { override let IKeyed.Id: Any = "second" }
            abstract class Leaves : Second(), Joins, IUserRecord, IOtherRecord
            class C : Leaves(), Joins, IUserRecord, IOtherRecord {
                override let Joins.Id: Any = "joined"
                override let Id: Int = 1
            }
            func Main() { let c = C(); Print("${(c as IRecord).Id} ${(c as IKeyed).Id} ${(c as IUserRecord).Id} ${c.Show()}") }
            """,
            "joined joined 1 row joined\n",
            WithLibrary);

    /// <summary>
    /// Subclasses keep the body, also below an <c>abstract</c> class and a class of .NET.
    /// </summary>
    [Fact]
    public Task Bodies_AreInheritedByClasses()
        => AssertRunsAsync(
            """
            import System
            abstract class Known : IUserRecord { override let Id: Int = 7 }
            class OfKnown : Known()
            abstract class Unknown : IUserRecord
            class OfUnknown : Unknown() { override let Id: Int = 8 }
            open class First : IUserRecord { override let Id: Int = 1 }
            class Second : First(), IRecord { override let Id: Int = 2 }
            class Again : UserRecord(), IUserRecord
            class OnlyRow : UserRecord(), IRecord
            func Show(row: IRecord) { Print(row.Show()) }
            func Main() { Show(OfKnown()); Show(OfUnknown()); Show(Second()); Show(Again()); Show(OnlyRow()) }
            """,
            "row 7\nrow 8\nrow 2\nrow 3\nrow 3\n",
            WithLibrary);

    /// <summary>
    /// A <c>public abstract</c> class of the program or a library has abstract members for those that it leaves out, but not for
    /// a settled one, nor one that .NET would take for it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Body_IsKeptBelowAPublicAbstractClass(bool isLibrary)
    {
        const string Bases = """
            public abstract class Cell : IFixedCell
            public abstract class Row : IUserRecord
            public abstract class Half : IHalfSource
            public abstract class Texts : ITextSource
            public interface IAnyValue { let Value: Any }
            public abstract class Valued : IAnyValue
            public abstract class Numbered : Valued(), INumberedCell
            """;
        const string Program = """
            import System
            class OwnCell : Cell(), IFixedCell { override let IFixedCell.Value: Any = "own" }
            class Written : Row() { override let Id: Int = 5 }
            class Explicit : Row(), IUserRecord { override let IUserRecord.Id: Int = 6 }
            class Text : Half(), IHalfSource { override func Read(): String = "text" }
            class Added : Texts(), IHalfSource { override func Read(): String = "added" }
            class OfNumbered : Numbered() { override let Value: String = "value" }
            func Main() {
                let cell: ICell = OwnCell()
                cell.Value = 1
                Print("${cell.Value} ${(OwnCell() as IFixedCell).Value}")
                Print("${(Written() as IRecord).Id} ${Written().Id} ${(Explicit() as IRecord).Id}")
                Print("${(Text() as INumberSource).Read()} ${(Text() as ITextSource).Read()}")
                Print("${(Added() as INumberSource).Read()} ${(Added() as ITextSource).Read()}")
                Print("${(OfNumbered() as ICell).Value} ${OfNumbered().Value}")
            }
            """;
        const string Expected = "body own\n5 5 6\n1 text\n1 added\nbody value\n";
        if (!isLibrary)
        {
            await AssertRunsAsync($"{Program}\n{Bases}", Expected, WithLibrary);
            return;
        }

        using var library = new SilkLibrary("Bases", $"import System\n{Bases}\nfunc Main() {{ }}", WithLibrary);
        await AssertRunsAsync(Program, Expected, library.Options);
    }

    /// <summary>
    /// A subclass can add the interface with the body to a <c>public abstract</c> class of the program that leaves out a member
    /// which .NET would take for the settled one. In a library, that class has an abstract member for it, so it is an error.
    /// </summary>
    [Fact]
    public async Task Body_ThatASubclassAdds_IsKept()
    {
        const string Bases = """
            public interface IAnyValue { let Value: Any }
            public abstract class Valued : IAnyValue
            """;
        const string Program = """
            import System
            class C : Valued(), INumberedCell { override let Value: String = "value" }
            func Main() { Print("${(C() as ICell).Value} ${C().Value}") }
            """;
        await AssertRunsAsync($"{Program}\n{Bases}", "body value\n", WithLibrary);

        using var library = new SilkLibrary("Bases", $"import System\n{Bases}\nfunc Main() {{ }}", WithLibrary);
        AssertDiagnostics(library.Options, Program, "SILK2198 2:7: 'C' does not implement 'ICell.Value: Any'");
    }

    /// <summary>
    /// A <c>public abstract</c> class can leave out a method where a class has a property of the name, of Silk or with a C# body,
    /// or a method named like the getter of a settled property, which .NET would take for it.
    /// </summary>
    [Fact]
    public Task MemberOfTheOtherKind_BesideALeftOutOne_KeepsItsImplementation()
        => AssertRunsAsync(
            """
            import System
            public interface IProperty { let X: Int }
            public interface IMethod { func X(): Int }
            public abstract class Silk : IMethod
            class OfSilk : Silk(), IProperty { override let IProperty.X: Int = 1; override func X(): Int = 3 }
            public abstract class DotNet : ISizedSizer
            class OfDotNet : DotNet() { override func Size(): Int = 4 }
            public interface IGetter { func get_Value(): Any }
            public abstract class Getter : IGetter
            class OfGetter : Getter(), INumberedCell, IGetter { override func IGetter.get_Value(): Any = "method" }
            func Main() {
                Print("${(OfSilk() as IProperty).X} ${OfSilk().X()}")
                Print("${(OfDotNet() as ISized).Size} ${OfDotNet().Size()}")
                Print("${(OfGetter() as ICell).Value} ${(OfGetter() as IGetter).get_Value()}")
            }
            """,
            "1 3\n1 4\nbody method\n",
            WithLibrary);

    /// <summary>
    /// A member keeps its body beside one with another type, whether that is written or inferred, also if Silk cannot declare it.
    /// A property with a body does not keep a type from implementing a method of the same name, nor the reverse. In an
    /// interface, a member that is not virtual or a class that does not list the interface, one of the same type is no match for
    /// .NET either.
    /// </summary>
    [Fact]
    public Task Body_StaysBesideAnUnrelatedMember()
        => AssertRunsAsync(
            """
            import System
            class Written : IFullRecord { override let Id: Int = 7; override let IFullRecord.Name: String = "w" }
            class Inferred : IFullRecord { override let Id = 8; override let IFullRecord.Name: String = "i" }
            interface Named : IFullRecord { override var Name: String get() = "n" }
            class OfNamed : Named { override let Id: Int = 9 }
            class Own : IFullRecord { override let Id: Int = 1; override let Name = "e" }
            class Sized : ISizedSizer { override func Size(): Int = 3 }
            class Sizer : ISizerOfSized { override let Size: Int = 4 }
            class Text : IFixedCell { override let Value: String = "own" }
            class Plain : INumberedCell { let Value: Any = "own" }
            open class Numbered : INumberedCell
            open class Unlisted : Numbered() { open let Value: Any = "own" }
            func Main() {
                Print("${(Written() as IFullRecord).Id} ${Inferred().Id} ${OfNamed().Name}")
                Print("${(Own() as IFullRecord).Name} ${(Own() as IOptionalRecord).Name}")
                Print("${Sized().Size()} ${(Sized() as ISized).Size} ${(Sized() as ISizer).Size()}")
                Print("${Sizer().Size} ${(Sizer() as ISized).Size} ${(Sizer() as ISizer).Size()}")
                Print("${(Text() as ICell).Value} ${Text().Value}, ${(Plain() as ICell).Value} ${Plain().Value}")
                Print("${(Unlisted() as ICell).Value} ${Unlisted().Value}")
            }
            """,
            "7 8 n\ne e\n3 1 3\n4 4 2\nbody own, body own\nbody own\n",
            WithLibrary);

    /// <summary>
    /// A member of a class does not implement one of an interface that only the .NET base class has (rule 4.10.3). Directly below
    /// an <c>abstract</c> class, .NET runs it all the same if it is virtual, as in C#, because no code can call the body.
    /// </summary>
    [Fact]
    public Task BodyInAnInterfaceOfTheDotNetBaseClass_IsReplacedOnlyBelowAnAbstractClass()
        => AssertRunsAsync(
            """
            import System
            open class A : AbstractMixedSource() { open func Read(): Int = 5 }
            open class B : MixedSource() { open func Read(): Int = 5 }
            class C : AbstractMixedSource() { func Read(): Int = 5 }
            func Read(source: IMixedSource): String = "${(source as INumberSource).Read()} ${(source as ITextSource).Read()}"
            func Main() { Print("${Read(A())}, ${Read(B())}, ${Read(C())}") }
            """,
            "5 text, 1 text, 1 text\n",
            WithLibrary);

    /// <summary>
    /// What the type must still do is reported as for interfaces of Silk.
    /// </summary>
    [Fact]
    public void WrongMembersBesideABody_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IUserRecord
            class B : IUserRecord { override let Id: Bool = true }
            class C : IMixedSource { override func Read(): Bool = true }
            class D : IMixedSource { func Read(): Int = 1 }
            class E : IHalfSource
            class F : IUserRecord, IOtherRecord { override let Id: Int = 1 }
            interface G : IUserRecord, IOtherRecord
            open class Named { open func get_Id(): Any = "wrong" }
            class H : Named(), IUserRecord { override let Id: Int = 7 }
            func Main() { }
            """,
            "SILK2198 2:7: 'A' does not implement 'IUserRecord.Id: Int'",
            "SILK2126 3:42: 'Id' returns 'Bool', but 'IUserRecord.Id' returns 'Int'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2126 4:48: 'Read' returns 'Bool', but 'INumberSource.Read' returns 'Int'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2223 5:31: 'Read' must be marked 'override' because it implements 'INumberSource.Read'",
            "SILK2198 6:7: 'E' does not implement 'ITextSource.Read(): String'",
            "SILK2267 7:24: 'F' inherits 'Id' from both 'IUserRecord' and 'IOtherRecord'; implement it explicitly, as 'override let IRecord.Id'",
            "SILK2267 8:28: 'G' inherits 'Id' from both 'IUserRecord' and 'IOtherRecord'; implement it explicitly, as 'override var IRecord.Id'",
            "SILK2330 10:20: The method 'Named.get_Id' cannot implement the getter of 'IRecord.Id'; implement the property explicitly, as 'override let IRecord.Id'");

    /// <summary>
    /// A body settles nothing about a member that an <c>abstract</c> base class has, nor about an override of that. So a member of
    /// the class that does not fit it is an error, not unrelated.
    /// </summary>
    [Fact]
    public void BodyBesideAnOverrideOfAMemberOfTheBaseClass_DoesNotSettleIt()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface S : ITextSource { override func Read(): String = "s" }
            open class A { func Read(): Bool = true }
            abstract class B : A(), ITextSource
            class C : B(), S, IMixedSource
            func Main() { }
            """,
            "SILK2225 5:16: 'C' cannot inherit both 'A.Read' and 'S.Read' because no return type fits both");

    /// <summary>
    /// Nor does a body settle an override whose type is more specific, if .NET takes a member of the class for what it overrides:
    /// that member would run for the override too, whose type it does not fit.
    /// </summary>
    [Fact]
    public void BodyBesideAMemberThatDotNetTakesForWhatIsOverridden_DoesNotSettleTheOverride()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface S : IRecord { override let Id: String }
            interface T : IRecord {
                override var Id: String
                    get() = "t"
            }
            open class A { open let Id: Any = 5 }
            class B : A(), S, IFiledRecord
            class C : A(), T, IFiledRecord
            class D : A(), T, IFiledRecord { override let IRecord.Id: String = "d" }
            func Main() { }
            """,
            "SILK2198 8:7: 'B' does not implement 'S.Id: String'",
            "SILK2198 9:7: 'C' does not implement 'T.Id: String'");

    /// <summary>
    /// A member with an error may be meant to choose one of two bodies, or to be what is left to do, as for interfaces of Silk.
    /// </summary>
    [Fact]
    public void BrokenMemberBesideABody_IsReportedAlone()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class Named { let Id: = 1 }
            class A : Named(), IUserRecord, IOtherRecord
            interface B : IUserRecord, IOtherRecord { override let IRecord.Id: = 1 }
            class C : B
            class D : IMixedSource, INumberReader { override func Read(n: Unknown): Int = 1 }
            struct E : IMixedSource, INumberReader { override func INumberSource.Read(n: Unknown): Int = 1 }
            interface F : IHalfSource { override func Read(n: Unknown): String = "f" }
            class G : F
            class H : IMixedSource, INumberReader { override func Other(n: Unknown): Int = 1 }
            func Main() { }
            """,
            "SILK1003 2:28: Expected type, got '='",
            "SILK1003 4:68: Expected type, got '='",
            "SILK2014 6:63: The type 'Unknown' could not be found",
            "SILK2014 7:78: The type 'Unknown' could not be found",
            "SILK2014 8:51: The type 'Unknown' could not be found",
            "SILK2267 10:25: 'H' inherits 'Read' from both 'IMixedSource' and 'INumberReader'; override it to choose one",
            "SILK2014 10:64: The type 'Unknown' could not be found");

    /// <summary>
    /// .NET matches an accessor or method of the same type by its name, and no bridge can call the body. So a member that does not
    /// implement the settled one cannot be like that, marked <c>override</c> or not.
    /// </summary>
    [Fact]
    public void MemberThatDotNetWouldTakeForASettledOne_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IFixedCell { override let Value: Any = "own" }
            struct B : IFixedCell { override let Value: Any = "own" }
            abstract class Base : IFixedCell
            class C : Base() { override let Value = "own" as Any }
            open class D : INumberedCell { open let Value: Any = "own" }
            func Main() { }
            """,
            "SILK2211 2:37: Property 'Value' must be declared with 'var' because 'ICell.Value' has a setter",
            "SILK2211 3:38: Property 'Value' must be declared with 'var' because 'ICell.Value' has a setter",
            "SILK2211 5:33: Property 'Value' must be declared with 'var' because 'ICell.Value' has a setter",
            "SILK2211 6:41: Property 'Value' must be declared with 'var' because 'ICell.Value' has a setter");

    [Fact]
    public Task MemberThatDotNetWouldTakeForASettledOne_CanBeAVar()
        => AssertRunsAsync(
            """
            import System
            class A : IFixedCell { override var Value: Any = "own" }
            open class D : INumberedCell { override var Value: Any = "own" }
            func Main() { Console.WriteLine(A().Value); Console.WriteLine(D().Value) }
            """,
            "own\nown\n",
            WithLibrary);

    /// <summary>
    /// A member that a base class has, because its body is beside no other, stays one of the subclasses. They cannot hide it.
    /// </summary>
    [Fact]
    public void SubclassOfAClassWithTheMember_KeepsTheConflict()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class Base : INumberReader { func Use(): Int = Read() }
            class A : Base(), ITextSource
            class B : Base(), ITextSource { override func ITextSource.Read(): String = "b"; func Read(): Bool = true }
            class C : Base(), ITextSource { override func ITextSource.Read(): String = "c"; func Use2(): Int = Read() }
            func Main() { }
            """,
            "SILK2225 3:19: 'A' cannot inherit both 'INumberSource.Read' and 'ITextSource.Read' because no return type fits both",
            "SILK2223 4:86: 'Read' must be marked 'override' because it implements 'INumberSource.Read'");

    /// <summary>
    /// The settled members are used through their interfaces, as those that an interface of Silk implements explicitly, but not
    /// on <c>super</c> yet, also where the type implements the other member explicitly. The type does not have their default
    /// values either.
    /// </summary>
    [Fact]
    public void UseOfASettledMemberOnTheType_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IMixedSource { func Use(): Int = super.Read() }
            class B : IWrittenSource
            interface C : IWrittenSource { func Use(): String = Read() }
            class D : INumberStepper { override func Next(by: Int): Int = by }
            struct E(var N: Int) : INumberStepper { override mutating func Next(by: Int): Int { N += by; return N } }
            class F : ISizerOfSized { override let Size: Int = 1 }
            class G : IUserRecord { override let IUserRecord.Id: Int = 1 }
            func Main() {
                Print(A().Read())
                Print(B().Read())
                Print(D().Next())
                Print(E(1).ShowNext())
                Print(F().Size())
                Print(G().Id)
            }
            """,
            "SILK2015 2:50: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler",
            "SILK2315 4:53: 'IWrittenSource' implements 'Read' only for 'ITextSource' and 'INoteSource'; use it on '(self as ITextSource)' or '(self as INoteSource)'",
            "SILK2315 10:15: 'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(A() as INumberSource)' or '(A() as ITextSource)'",
            "SILK2315 11:15: 'IWrittenSource' implements 'Read' only for 'ITextSource' and 'INoteSource'; use it on '(B() as ITextSource)' or '(B() as INoteSource)'",
            "SILK2050 12:20: No argument for parameter 'by' of 'D.Next'",
            "SILK2285 13:16: Calling the default 'IStepper.ShowNext' would change a copy of 'E', because its 'Next' is 'mutating'; convert it to 'IStepper' first and use that value, as in 'let i: IStepper = E(1)'",
            "SILK2058 14:15: 'Size' is a property of type 'Int' and cannot be called",
            "SILK2315 15:15: 'G' implements 'Id' only for 'IUserRecord' and 'IRecord'; use it on '(G() as IUserRecord)' or '(G() as IRecord)'");

    /// <summary>
    /// A value of the C# interface itself, or of one that extends it, does not have the settled members either.
    /// </summary>
    [Fact]
    public void UseOfASettledMemberOnAValueOfTheInterface_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Extends : IMixedSource
            func OfTwo(source: IWrittenSource): String = source.Read()
            func OfTwoTypes(source: IMixedSource): Int = source.Read()
            func OfExtending(source: IMixedReader): Int = source.Read()
            func OfSilk(source: Extends): Int = source.Read()
            func Get(cell: INumberedCell): Any = cell.Value
            func Set(cell: INumberedCell) { cell.Value = 1 }
            func OfKind(sizes: ISizes): Int = sizes.Size
            func OfOtherKind(sizes: ISizes): Int = sizes.Size()
            func OfMethod(sized: ISizedSizer): Int = sized.Size
            func OfProperty(sizer: ISizerOfSized): Int = sizer.Size()
            func OfType(): String = IWrittenSource.Read()
            class Super : IWrittenSource { func Use(): String = super<IWrittenSource>.Read() }
            func Main() { }
            """,
            "SILK2315 3:53: 'IWrittenSource' implements 'Read' only for 'ITextSource' and 'INoteSource'; use it on '(source as ITextSource)' or '(source as INoteSource)'",
            "SILK2315 4:53: 'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(source as INumberSource)' or '(source as ITextSource)'",
            "SILK2315 5:54: 'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(source as INumberSource)' or '(source as ITextSource)'",
            "SILK2315 6:44: 'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(source as INumberSource)' or '(source as ITextSource)'",
            "SILK2315 7:43: 'INumberedCell' implements 'Value' only for 'ICell' and 'INumbered'; use it on '(cell as ICell)' or '(cell as INumbered)'",
            "SILK2315 8:38: 'INumberedCell' implements 'Value' only for 'ICell' and 'INumbered'; use it on '(cell as ICell)'",
            "SILK2315 9:41: 'ISizes' implements 'ISized.Size' only for 'ISized'; use it on '(sizes as ISized)'",
            "SILK2315 10:46: 'ISizes' implements 'ISizer.Size' only for 'ISizer'; use it on '(sizes as ISizer)'",
            "SILK2084 11:48: 'ISizer.Size' is a method and must be called",
            "SILK2058 12:52: 'Size' is a property of type 'Int' and cannot be called",
            "SILK2065 13:40: The type 'IWrittenSource' has no member named 'Read'",
            "SILK2015 14:75: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler");

    /// <summary>
    /// The receiver of a safe call may be null, so the advice is a cast that keeps null.
    /// </summary>
    [Fact]
    public void SafeCallOfAMemberOnlyInAnInterface_SuggestsANullableCast()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            struct Mine : IUserRecord { override let IUserRecord.Id: Int = 1 }
            struct Mixed : IMixedSource
            struct Steps(var N: Int) : INumberStepper { override mutating func Next(by: Int): Int { N += by; return N } }
            func OfMine(value: Mine?) { value?.Id }
            func OfMixed(value: Mixed?) { value?.Read() }
            func OfSteps(value: Steps?) { value?.ShowNext() }
            func OfMethod(value: IMixedSource?) { value?.Read() }
            func OfProperty(value: INumberedCell?) { value?.Value; value?.Value = 1 }
            func OfIndexer(value: ICabinet?) { value?[0]; value?[0] = "" }
            func OfPresent(value: ICabinet?) { if value != null { value[0] }; value!![0] }
            func Main() { }
            """,
            "SILK2315 5:36: 'Mine' implements 'Id' only for 'IUserRecord' and 'IRecord'; use it on '(value as IUserRecord?)' or '(value as IRecord?)'",
            "SILK2315 6:38: 'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(value as INumberSource?)' or '(value as ITextSource?)'",
            "SILK2285 7:38: Calling the default 'IStepper.ShowNext' would change a copy of 'Steps', because its 'Next' is 'mutating'; convert it to 'IStepper?' first and use that value, as in 'let i: IStepper? = value'",
            "SILK2315 8:46: 'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(value as INumberSource?)' or '(value as ITextSource?)'",
            "SILK2315 9:49: 'INumberedCell' implements 'Value' only for 'ICell' and 'INumbered'; use it on '(value as ICell?)' or '(value as INumbered?)'",
            "SILK2315 9:63: 'INumberedCell' implements 'Value' only for 'ICell' and 'INumbered'; use it on '(value as ICell?)'",
            "SILK2315 10:41: 'ICabinet' implements 'subscript' only for 'IBin' and 'IDrawer'; use it on '(value as IBin?)' or '(value as IDrawer?)'",
            "SILK2315 10:52: 'ICabinet' implements 'subscript' only for 'IBin' and 'IDrawer'; use it on '(value as IDrawer?)'",
            "SILK2315 11:60: 'ICabinet' implements 'subscript' only for 'IBin' and 'IDrawer'; use it on '(value as IBin)' or '(value as IDrawer)'",
            "SILK2315 11:74: 'ICabinet' implements 'subscript' only for 'IBin' and 'IDrawer'; use it on '(value!! as IBin)' or '(value!! as IDrawer)'");

    /// <summary>
    /// What <see cref="SafeCallOfAMemberOnlyInAnInterface_SuggestsANullableCast"/> suggests gives null for null.
    /// </summary>
    [Fact]
    public Task NullableCastToTheInterface_KeepsNull()
        => AssertRunsAsync(
            """
            import System
            interface Has { let Id: Int; func Name(): String }
            struct Mine : Has { override let Has.Id: Int = 1; override func Has.Name(): String = "mine" }
            interface Steps { func Step(); func Twice(): String { Step(); Step(); return "twice" }; var Size: Int get() = 2 }
            struct Counter(var N: Int) : Steps { override mutating func Step() { N += 1 } }
            func OfMine(value: Mine?): String = "${(value as Has?)?.Id} ${(value as Has?)?.Name()}"
            func OfCounter(value: Counter?): String = "${(value as Steps?)?.Size} ${(value as Steps?)?.Twice()}"
            func OfLibrary(source: IMixedSource?, cell: INumberedCell?, cabinet: ICabinet?): String
                = "${(source as INumberSource?)?.Read()} ${(cell as ICell?)?.Value} ${(cabinet as IBin?)?[0]}"
            class Cell : INumberedCell
            func Main() {
                Print("${OfMine(null)}, ${OfCounter(null)}, ${OfLibrary(null, null, null)}")
                Print("${OfMine(Mine())}, ${OfCounter(Counter(0))}, ${OfLibrary(MixedSource(), Cell(), Cabinet())}")
            }
            """,
            """
            null null, null null, null null null
            1 mine, 2 twice, 1 body bin 0

            """,
            WithLibrary);

    /// <summary>
    /// An interface of a Silk assembly that extends the C# interface is as one of the program. It can override the members or
    /// implement them again.
    /// </summary>
    [Fact]
    public void UseOfASettledMemberOnAnInterfaceOfASilkLibrary_IsReported()
    {
        const string Interfaces = """
            import System
            public interface Extends : IMixedSource
            public interface Overrides : IMixedSource { override func Read(): Int = 9 }
            public interface Implements : IWrittenSource { override func ITextSource.Read(): String = "own" }
            public interface Adds : ITextOfNote, INumberReader

            """;
        const string Uses = """
            func OfExtending(source: Extends): Int = source.Read()
            func OfOverriding(source: Overrides): Int = source.Read()
            func OfImplementing(source: Implements): String = source.Read()
            func OfOther(source: Adds): String = source.Read()
            func Main() { }
            """;
        const string First = "'IMixedSource' implements 'Read' only for 'INumberSource' and 'ITextSource'; use it on '(source as INumberSource)' or '(source as ITextSource)'";
        const string Second = "'Implements' implements 'Read' only for 'ITextSource' and 'INoteSource'; use it on '(source as ITextSource)' or '(source as INoteSource)'";
        using var library = new SilkLibrary("Sources", $"{Interfaces}func Main() {{ }}", WithLibrary);

        AssertDiagnostics(WithLibrary, Interfaces + Uses, $"SILK2315 6:49: {First}", $"SILK2315 8:58: {Second}");
        AssertDiagnostics(library.Options, $"import System\n{Uses}", $"SILK2315 2:49: {First}", $"SILK2315 4:58: {Second}");
    }

    /// <summary>
    /// A member without a body is still one of the interface, and so is one with a body beside no other. The settled ones are
    /// used through their interfaces.
    /// </summary>
    [Fact]
    public Task OtherMembersOfTheInterface_AreUsedOnItsValues()
        => AssertRunsAsync(
            """
            import System
            class Row : IUserRecord { override let Id: Int = 7 }
            class Cell : INumberCell { override var Value: Int = 1 }
            class Half : IHalfSource { override func Read(): String = "half" }
            class Note : ITextOfNote { override func INoteSource.Read(): String = "note" }
            class Number : INumberReader
            class Sized : ISizedSizer { override func Size(): Int = 3 }
            class Sizer : ISizerOfSized { override let Size: Int = 4 }
            func Id(row: IUserRecord): Int = row.Id + 1
            func Set(cell: INumberCell): Int { cell.Value = 5; return cell.Value }
            func OfHalf(source: IHalfSource): String = source.Read()
            func OfNote(source: ITextOfNote): String = source.Read()
            func OfNumber(source: INumberReader): Int = source.Read()
            func OfSizes(sized: ISizedSizer, sizer: ISizerOfSized): String = "${sized.Size()} ${sizer.Size}"
            func OfMixed(source: IMixedReader): String = "${(source as INumberSource).Read()} ${(source as ITextSource).Read()} ${source.ReadBoth()}"
            func Main() {
                Print("${Id(Row())} ${Set(Cell())} ${OfHalf(Half())} ${OfNote(Note())} ${OfNumber(Number())} ${OfSizes(Sized(), Sizer())}")
                Print(OfMixed(MixedReader()))
            }
            """,
            """
            8 5 half note 1 3 4
            1 text 1 text

            """,
            WithLibrary);

    /// <summary>
    /// An indexer that the C# interface implements beside another one like it is not one of its values, whatever its name is in
    /// .NET.
    /// </summary>
    [Fact]
    public void SubscriptOfASettledIndexer_IsReported()
    {
        const string First = "'ICabinet' implements 'subscript' only for 'IBin' and 'IDrawer'; use it on '(cabinet as IBin)' or '(cabinet as IDrawer)'";
        const string Assigned = "'ICabinet' implements 'subscript' only for 'IBin' and 'IDrawer'; use it on '(cabinet as IDrawer)'";
        using var library = new SilkLibrary("Cabinets", "import System\npublic interface Extends : ICabinet\nfunc Main() { }", WithLibrary);

        AssertDiagnostics(
            library.Options,
            """
            import System
            func Get(cabinet: ICabinet): String = cabinet[0]
            func Set(cabinet: ICabinet) { cabinet[0] = "" }
            func Change(cabinet: ICabinet) { cabinet[0] += "" }
            func OfExtending(cabinet: Extends): String = cabinet[0]
            func OfOther(cabinet: INamedCabinet): String = cabinet[0]
            func Main() { }
            """,
            $"SILK2315 2:46: {First}",
            $"SILK2315 3:38: {Assigned}",
            $"SILK2315 4:41: {Assigned}",
            $"SILK2315 5:53: {First}",
            "SILK2007 6:56: Argument for parameter 'name' of 'INamedCabinet.subscript': cannot convert type 'Int' to 'String'");
    }

    /// <summary>
    /// An indexer without a body is still one of the interface, and so are one beside no other like it and one that hides the one
    /// with the body. The settled ones are used through their interfaces.
    /// </summary>
    [Fact]
    public Task OtherIndexersOfTheInterface_AreUsedOnItsValues()
        => AssertRunsAsync(
            """
            import System
            func OfOne(desk: IDesk): String { desk[1] = "pen"; return "${desk[1]}, ${(desk as IBin)[1]}" }
            func OfTwo(cabinet: ICabinet): String { (cabinet as IDrawer)[2] = "key"; return "${(cabinet as IBin)[2]}, ${(cabinet as IDrawer)[2]}" }
            func OfNone(rack: IRack): String = "${rack[3]}, ${rack["three"]}"
            func OfHiding(shelf: IDeepBin): String = "${shelf[4]}, ${(shelf as IBin)[4]}"
            func OfAnother(cabinet: INamedCabinet): String = cabinet["five"]
            func Main() {
                Print(OfOne(WorkDesk())); Print(OfTwo(Cabinet())); Print(OfNone(Rack())); Print(OfHiding(DeepBin())); Print(OfAnother(Cabinet()))
            }
            """,
            """
            pen at 1, desk 1
            drawer 2 = key
            bin 2, drawer 2
            rack 3, named three
            deep 4, front 4
            named five

            """,
            WithLibrary);
}
