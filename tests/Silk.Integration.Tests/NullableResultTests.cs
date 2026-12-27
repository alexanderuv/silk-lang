using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Integration.Tests.NullableExplicitImplementationTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Methods and properties of C# that may be null where the C# interface never is, and an interface of Silk that overrides the
/// member (the last point of rule 4.10.3). The parameters are in
/// <see cref="NullableOverloadTests"/>, and explicit implementations in <see cref="NullableExplicitImplementationTests"/>.
/// </summary>
public sealed class NullableResultTests
{
    /// <summary>
    /// The default runs in both forms of the override, for a class of the program and below one of a library, and no null reaches
    /// the caller through any of the interfaces.
    /// </summary>
    [Theory]
    [InlineData("Donor")]
    [InlineData("FinalDonor")]
    [InlineData("LooseDonor")]
    [InlineData("MarkedDonor")]
    [InlineData("RelayingDonor")]
    [InlineData("FinalRelayingDonor")]
    [InlineData("SpentDonor")]
    [InlineData("RenewedDonor")]
    [InlineData("Stranger")]
    [InlineData("FinalStranger")]
    public Task MemberThatMayBeNull_LeavesTheInterfaceToItsDefault(string baseClass) => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public open class B : {{baseClass}}(), Gives
        public open class BX : {{baseClass}}(), GivesX
        public abstract class Between : {{baseClass}}(), Gives
        """,
        $$"""
        class A : {{baseClass}}(), Gives
        class AX : {{baseClass}}(), GivesX
        class Below : B()
        class BelowX : BX()
        class Last : Between()
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(AX()))
            Print(Donors.Read(B()))
            Print(Donors.Read(BX()))
            Print(Donors.Read(Below()))
            Print(Donors.Read(BelowX()))
            Print(Donors.Read(Last()))
            let gives: Gives = A()
            Print("${gives.Give().Length} ${gives.Gift.Length} ${(A() as IDonor).Give().Length}")
        }
        """,
        """
        Gives Gives
        GivesX GivesX
        Gives Gives
        GivesX GivesX
        Gives Gives
        GivesX GivesX
        Gives Gives
        5 5 5

        """,
        WithLibrary);

    /// <summary>
    /// The class itself still has the members of C#.
    /// </summary>
    [Fact]
    public Task MemberThatMayBeNull_StaysTheOneOfTheClass() => AssertRunsAsync(
        $$"""
        import System
        {{Interfaces}}
        class A : Donor(), Gives {
            func Own(): String = "${Give() ?? "null"} ${Gift ?? "null"} ${super.Give() ?? "null"}"
        }
        func Main() {
            Print(A().Own())
            Print(A().Give() ?? "null")
            Print(A().Gift ?? "null")
        }
        """,
        """
        null null null
        null
        null

        """,
        WithLibrary);

    [Theory]
    [InlineData("SureDonor")]
    [InlineData("MarkedSureDonor")]
    public Task MemberThatIsNeverNull_ComesBeforeTheDefault(string baseClass) => AssertRunsWithLibraryAsync(
        Interfaces,
        $$"""
        class A : {{baseClass}}(), Gives
        class AX : {{baseClass}}(), GivesX
        class M : {{baseClass}}(), Must
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(AX()))
            Print(Donors.Read(M()))
        }
        """,
        $"""
        {baseClass} {baseClass}
        {baseClass} {baseClass}
        {baseClass} {baseClass}

        """,
        WithLibrary);

    /// <summary>
    /// What implements the interface in C# stays, although another member of the class may be null. Without an interface of Silk,
    /// everything stays.
    /// </summary>
    [Fact]
    public Task WhatImplementsTheInterfaceInCSharp_Stays() => AssertRunsWithLibraryAsync(
        Interfaces,
        """
        class Worn : WornDonor(), Gives
        class Plain : Donor(), IDonor
        func Main() {
            Print(Donors.Read(Worn()))
            Print(Donors.Read(Plain()))
        }
        """,
        """
        SureDonor SureDonor
        null null

        """,
        WithLibrary);

    /// <summary>
    /// An own member that is never null implements the interface. Below a class that has the explicit default, it does so only if
    /// its class lists the interface again (rule 4.10.6).
    /// </summary>
    [Fact]
    public Task OverrideThatIsNeverNull_ComesBeforeTheDefault() => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public open class Heir : Donor() {{Own}}
        public abstract class Between : Donor(), Gives
        public abstract class BetweenOwn : Donor(), Gives {{Own}}
        public open class B : Donor(), Gives
        public open class BX : Donor(), GivesX
        """,
        $$"""
        class A : Donor(), Gives {{Own}}
        class AX : Donor(), GivesX {{Own}}
        class M : Donor(), Must {{Own}}
        class Inheriting : Heir(), Gives
        class InheritingX : Heir(), GivesX
        class Last : Between() {{Own}}
        class LastOwn : BetweenOwn()
        class Below : B() {{Own}}
        class BelowX : BX() {{Own}}
        class AgainX : BX(), GivesX {{Own}}
        class Half : Donor(), Gives { override func Give(): String = "own" }
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(AX()))
            Print(Donors.Read(M()))
            Print(Donors.Read(Inheriting()))
            Print(Donors.Read(InheritingX()))
            Print(Donors.Read(Last()))
            Print(Donors.Read(LastOwn()))
            Print(Donors.Read(Below()))
            Print(Donors.Read(BelowX()))
            Print(Donors.Read(AgainX()))
            Print(Donors.Read(Half()))
        }
        """,
        """
        own own
        own own
        own own
        own own
        own own
        own own
        own own
        own own
        GivesX GivesX
        own own
        own Gives

        """,
        WithLibrary);

    /// <summary>
    /// A property has one type for both directions, so both accessors are left to the default, also if only one differs. A struct
    /// has no base class, so its defaults run as before.
    /// </summary>
    [Fact]
    public Task PropertyWithASetter_LeavesBothAccessorsToTheDefault() => AssertRunsWithLibraryAsync(
        Interfaces,
        """
        class A : Store(), Stores
        class AX : Store(), StoresX
        class Strange : StrangeStore(), Stores
        class StrangeX : StrangeStore(), StoresX
        class Forgiving : ForgivingStore(), StoresX
        struct Point(let X: Int) : Gives
        struct PointX(let X: Int) : GivesX
        func Use(store: IStore) {
            store.Item = "four"
            Print(store.Item)
        }
        func Main() {
            Use(A())
            Use(Strange())
            Use(AX())
            Use(StrangeX())
            Use(Forgiving())
            Print(Donors.Read(Point(1)))
            Print(Donors.Read(PointX(1)))
        }
        """,
        """
        4
        Stores
        4
        Stores
        4
        StoresX
        4
        StoresX
        four
        Gives Gives
        GivesX GivesX

        """,
        WithLibrary);

    /// <summary>
    /// The inferred type of an override can depend on the members of its class, which are found without that type. One that may be
    /// null is reported.
    /// </summary>
    [Fact]
    public Task InferredOverride_CanUseTheMembersOfItsClass() => AssertRunsWithLibraryAsync(
        Interfaces,
        """
        class A : Donor(), Gives { override func Give() = super.Give() ?? "own"; override let Gift = Text() }
        class AX : Donor(), GivesX { override func Give() = super.Give() ?? "own"; override let Gift = Text() }
        open class Middle : Donor() { override func Give() = super.Give() ?? "middle" }
        class Last : Middle(), GivesX { override func Give() = super.Give() }
        interface Helped : IDonor { override func Give() = Help() }
        class Helping : Donor(), Helped
        func Help() = "${Helping().Give() ?? "help"}"
        func Text() = "text"
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(AX()))
            Print(Donors.Read(Last()))
            Print(Donors.Read(Helping()))
        }
        """,
        """
        own text
        own text
        middle GivesX
        help null

        """,
        WithLibrary);

    [Theory]
    [InlineData("Gives", "Gives")]
    [InlineData("GivesX", "IDonor")]
    public void InferredOverrideThatMayBeNull_IsReported(string @interface, string owner) => AssertBoth(
        $$"""
        class A : Donor(), {{@interface}} { override func Give() = super.Give(); override let Gift = Text() }
        func Text(): String? = null
        """,
        diagnostics => Assert.Equal(
            [
                $"SILK2126 'Give' returns 'String?', but '{owner}.Give' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
                $"SILK2126 'Gift' returns 'String?', but '{owner}.Gift' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
            ],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    [Fact]
    public Task BodyInTheCSharpInterface_IsReplacedInTheSameWay() => AssertRunsWithLibraryAsync(
        """
        public interface D : IDefaultDonor {
            override func Give(): String = "D"
            override var Gift: String get() = "D"
        }
        public interface DX : IDefaultDonor {
            override func IDefaultDonor.Give(): String = "DX"
            override var IDefaultDonor.Gift: String get() = "DX"
        }
        """,
        """
        class A : LooseDonor(), D
        class AX : LooseDonor(), DX
        class Plain : LooseDonor(), IDefaultDonor
        func Main() {
            Print(Donors.ReadDefault(A()))
            Print(Donors.ReadDefault(AX()))
            Print(Donors.ReadDefault(Plain()))
        }
        """,
        """
        D D
        DX DX
        null null

        """,
        WithLibrary);

    /// <summary>
    /// Without a default the class must implement the members, and the notes say how.
    /// </summary>
    [Theory]
    [InlineData("Donor", "Donor")]
    [InlineData("FinalDonor", "FinalDonor")]
    [InlineData("LooseDonor", "LooseDonor")]
    [InlineData("MarkedDonor", "MarkedDonor")]
    [InlineData("RelayingDonor", "RelayingDonor")]
    [InlineData("SpentDonor", "SpentDonor")]
    [InlineData("RenewedDonor", "Donor")]
    [InlineData("Stranger", "Stranger")]
    public void WithoutADefault_TheClassMustImplementTheMembers(string baseClass, string declaring) => AssertBoth(
        $"class A : {baseClass}(), Must",
        diagnostics =>
        {
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal(
                "SILK2198 'A' does not implement 'Must.Give(): String' and 'Must.Gift: String'",
                $"{diagnostic.Descriptor.Id} {diagnostic.Message}");
            Assert.Equal(
                [
                    $"'{declaring}.Give()' may return null; implement the member explicitly, as 'override func Must.Give()'",
                    $"'{declaring}.Gift' may be null; implement the member explicitly, as 'override let Must.Gift: String'",
                ],
                diagnostic.Notes.Select(static note => note.Message));
        });

    /// <summary>
    /// What the notes of that error say compiles, and no null is left.
    /// </summary>
    [Theory]
    [InlineData("Donor")]
    [InlineData("RenewedDonor")]
    [InlineData("Stranger")]
    public Task WayOutOfThatError_Compiles(string baseClass) => AssertRunsWithLibraryAsync(
        Interfaces,
        $$"""
        class A : {{baseClass}}(), Must {
            override func Must.Give(): String = "own"
            override let Must.Gift: String = "own"
        }
        func Main() { Print(Donors.Read(A())) }
        """,
        """
        own own

        """,
        WithLibrary);

    /// <summary>
    /// No null comes through where a class below one of a library lists the interface again and has a member that is unrelated to
    /// it, because .NET would take that for the interface.
    /// </summary>
    [Fact]
    public Task UnrelatedMemberBelowTheDefault_IsNotTakenForTheInterface() => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public open class BX : Donor(), GivesX
        public abstract class Between : Donor(), GivesX
        public open class Shop : Store(), StoresX
        """,
        """
        class A : BX(), IDonor { override func Give(): String? = null; override let Gift: String? = null }
        class Last : Between(), IDonor { override func Give(): String? = null; override let Gift: String? = null }
        class Mine : Shop(), IStore { override var Item: String? = null }
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(Last()))
            Print((Mine() as IStore).Item)
        }
        """,
        """
        GivesX GivesX
        GivesX GivesX
        StoresX

        """,
        WithLibrary);

    /// <summary>
    /// One member of the class is for all that a member of a Silk interface overrides, so if one of them may be null and the other
    /// not, the class must implement them again.
    /// </summary>
    [Theory]
    [InlineData("INullableDonor, IDonor")]
    [InlineData("IDonor, INullableDonor")]
    [InlineData("Vague, IDonor")]
    public void OverrideOfAMemberThatMayBeNullToo_MustBeImplementedAgain(string interfaces) => AssertBoth(
        $$"""
        interface Vague { func Give(): String? = null }
        interface Joined : {{interfaces}} { override func Give(): String = "Joined" }
        class A : Stranger(), Joined { override let Gift: String = "own" }
        """,
        diagnostics => Assert.Equal(
            ["SILK2198 'A' does not implement 'Joined.Give(): String'"],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    /// <summary>
    /// A C# member that does not implement the interface for another reason too is an error, as one that is never null.
    /// </summary>
    [Theory]
    [InlineData("ShyDonor", "Gives", "SILK2340 'ShyDonor.Give' cannot implement 'Gives.Give' because it is protected; implement it explicitly, as 'override func Gives.Give'", "SILK2340 'ShyDonor.Gift' cannot implement 'Gives.Gift' because it is protected; implement it explicitly, as 'override let Gives.Gift'")]
    [InlineData("VagueDonor", "Gives", "SILK2198 'A' does not implement 'Gives.Give(): String' and 'Gives.Gift: String'")]
    [InlineData("LockedStore", "Stores", "SILK2198 'A' does not implement 'Stores.Item: String'")]
    public void MemberThatDoesNotFitOtherwise_IsAnError(string baseClass, string @interface, params string[] expected) => AssertBoth(
        $"class A : {baseClass}(), {@interface}",
        diagnostics => Assert.Equal(expected, diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    /// <summary>
    /// A body that another C# interface gives to the member is a second default. The error for a property names the property.
    /// </summary>
    [Fact]
    public void BodyInAnotherCSharpInterface_IsInConflictWithTheDefault() => AssertBoth(
        "class A : BornDonor(), Gives { override func Give(): String = \"own\" }",
        diagnostics => Assert.Equal(
            [
                "SILK2267 'A' inherits 'Gift' from both 'IBornDonor' and 'Gives'; implement it explicitly for one of them",
                "SILK2226 'A' cannot implement 'IDonor.Gift' because .NET would then run 'BornDonor.Gift' for 'IDonor.Gift', which differs in what is nullable; implement it explicitly, as 'override let IDonor.Gift'",
            ],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    /// <summary>
    /// Two defaults remain together where the C# member implements neither.
    /// </summary>
    [Fact]
    public void TwoDefaults_AreInConflict() => AssertBoth(
        "class A : Donor(), Gives, GivesX",
        diagnostics => Assert.Equal(
            [
                "SILK2267 'A' inherits 'Give' from both 'Gives' and 'GivesX'; implement it explicitly for one of them",
                "SILK2267 'A' inherits 'Gift' from both 'Gives' and 'GivesX'; implement it explicitly for one of them",
            ],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));
}
