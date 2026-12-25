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
    /// A member that Silk cannot declare keeps its body beside one with another type, whether that is written or inferred. A
    /// property with a body does not keep a type from implementing a method of the same name.
    /// </summary>
    [Fact]
    public Task Body_StaysBesideAnUnrelatedMember()
        => AssertRunsAsync(
            """
            import System
            class Written : IFullRecord { override let Id: Int = 7; override let IFullRecord.Name: String = "w" }
            class Inferred : IFullRecord { override let Id = 8; override let IFullRecord.Name: String = "i" }
            class Sized : ISizedSizer { override func Size(): Int = 3 }
            func Main() {
                Print("${(Written() as IFullRecord).Id} ${Inferred().Id}")
                Print("${Sized().Size()} ${(Sized() as ISized).Size} ${(Sized() as ISizer).Size()}")
            }
            """,
            "7 8\n3 1 3\n",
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
            class I : IFullRecord { override let Id: Int = 1; override let Name = "i" }
            func Main() { }
            """,
            "SILK2198 2:7: 'A' does not implement 'IUserRecord.Id: Int'",
            "SILK2126 3:42: 'Id' returns 'Bool', but 'IUserRecord.Id' returns 'Int'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2126 4:48: 'Read' returns 'Bool', but 'INumberSource.Read' returns 'Int'; an override returns the same type or a reference type that is a subtype of it",
            "SILK2223 5:31: 'Read' must be marked 'override' because it implements 'INumberSource.Read'",
            "SILK2198 6:7: 'E' does not implement 'ITextSource.Read(): String'",
            "SILK2267 7:24: 'F' inherits 'Id' from both 'IUserRecord' and 'IOtherRecord'; override it to choose one",
            "SILK2267 8:28: 'G' inherits 'Id' from both 'IUserRecord' and 'IOtherRecord'; override it to choose one",
            "SILK2330 10:20: The method 'Named.get_Id' cannot implement the getter of 'IRecord.Id'; implement the property explicitly, as 'override let IRecord.Id'",
            "SILK2226 11:64: 'I' cannot implement 'IOptionalRecord.Name' because its signature has a nullable type, which is not yet supported");

    /// <summary>
    /// The settled members are used through their interfaces, as those that an interface of Silk implements explicitly, but not
    /// on <c>super</c> yet. The type does not have their default values either.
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
            func Main() {
                Print(A().Read())
                Print(B().Read())
                Print(D().Next())
                Print(E(1).ShowNext())
            }
            """,
            "SILK2015 2:50: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler",
            "SILK2315 4:53: 'IWrittenSource' implements 'ITextSource.Read' only for 'ITextSource'; use it on '(... as ITextSource)'",
            "SILK2315 8:15: 'IMixedSource' implements 'INumberSource.Read' only for 'INumberSource'; use it on '(... as INumberSource)'",
            "SILK2315 9:15: 'IWrittenSource' implements 'ITextSource.Read' only for 'ITextSource'; use it on '(... as ITextSource)'",
            "SILK2050 10:20: No argument for parameter 'by' of 'D.Next'",
            "SILK2285 11:16: Calling the default 'IStepper.ShowNext' would change a copy of 'E', because its 'Next' is 'mutating'; call it on '(... as IStepper)'");
}
