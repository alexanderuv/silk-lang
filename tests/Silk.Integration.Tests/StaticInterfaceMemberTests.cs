using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The static members of .NET interfaces, used through an interface that extends theirs (rules 4.10.3 and 5.5.11).
/// </summary>
public sealed class StaticInterfaceMemberTests
{
    [Fact]
    public Task StaticMembers_AreUsedThroughAnInterfaceThatExtendsTheirs() => AssertRunsAsync(
        """
        interface I : IStaticDeck
        interface J : I
        interface Case : IStaticCase
        func Main() {
            Print("${I.Count} ${I.Name(1)} ${J.Count} ${J.Name(value: 2)}")
            Case.Open = 5
            Case.Open += Case.Size
            Case.Used = Case.Open
            Case.Used += 1
            Print("${IStaticCase.Open} ${IStaticCase.Used} ${Case.Used}")
        }
        """,
        """
        52 IStaticDeck 1 52 IStaticDeck 2
        9 10 10

        """,
        WithLibrary);

    [Fact]
    public async Task StaticMembers_AreUsedThroughAnInterfaceOfAnotherSilkAssembly()
    {
        using var library = new SilkLibrary("Decks", "namespace Decks\npublic interface I : IStaticDeck\nfunc Main() { }", WithLibrary);
        await AssertRunsAsync(
            "import Decks\ninterface J : I\nfunc Main() { Print(\"${I.Count} ${J.Count} ${J.Name(1)}\") }",
            "52 52 IStaticDeck 1\n",
            library.Options);
    }

    /// <summary>
    /// Inside the interface they come before what the top level declares, and after locals and parameters (rule 4.17.7).
    /// </summary>
    [Fact]
    public Task StaticMembers_AreUsedByNameAloneInTheInterface() => AssertRunsAsync(
        """
        func Count(): Int = 1
        func Name(value: Int): String = "top level"
        func Name(value: Bool): String = "top level $value"
        interface I : IStaticDeck {
            func All(size: Int = Count): String = "$size $Count ${Name(1)}, ${Name(true)}"
            func Local(Count: Int): Int = Count
        }
        class C : I
        func Main() {
            let i: I = C()
            Print(i.All())
            Print(i.Local(7))
        }
        """,
        """
        52 52 IStaticDeck 1, top level true
        7

        """,
        WithLibrary);

    /// <summary>
    /// A member that another interface hides is not used, whatever order the interfaces are listed in, and also between the
    /// interfaces of a library.
    /// </summary>
    [Fact]
    public Task HiddenStaticMember_IsNotUsed() => AssertRunsAsync(
        """
        interface I : IStaticDeck, IStaticCase
        interface J : IStaticShelf, IStaticDeck
        func Main() {
            Print("${I.Count} ${I.Name(1)}, ${J.Count} ${J.Name(2)}, ${IStaticShelf.Count} ${IStaticShelf.Name(3)}")
        }
        """,
        "520 IStaticCase 1, 520 IStaticCase 2, 520 IStaticCase 3\n",
        WithLibrary);

    /// <summary>
    /// A member that is not static is used through a value, also when an unrelated interface has the same one, and so are both
    /// kinds where the name before the dot means both (rule 6.26.3).
    /// </summary>
    [Fact]
    public Task MembersOfBothKinds_AreToldApartByTheUse() => AssertRunsAsync(
        """
        interface Named {
            var Count: Int get() = 8
            func Name(number: Int): String = "object $number"
        }
        interface I : Named, IStaticDeck
        interface Case : IStaticCase
        class C : I, Case
        func Main() {
            let i: I = C()
            Print("${i.Count} ${i.Name(number: 1)}, ${I.Count} ${I.Name(value: 1)}")
            let Case: Case = C()
            Print("${Case.Count} ${Case.Name(2)}, ${Case.Name("b")}")
        }
        """,
        """
        8 object 1, 52 IStaticDeck 1
        520 IStaticCase 2, object b

        """,
        WithLibrary);

    /// <summary>
    /// A use that can mean both kinds means the one that is not static, if the two come from unrelated interfaces, whatever
    /// their order is, also where the interface overrides that one.
    /// </summary>
    [Fact]
    public Task MemberThatIsNotStatic_ComesFirstWhereBothCanBeMeant() => AssertRunsAsync(
        """
        interface I : IStaticDeck, IObjectPile { func All(name: String = Name(1)): String = "$name ${Name(2)} $Count" }
        interface J : IObjectPile, IStaticDeck { func Each(): String = "${Name(1)} $Count" }
        interface K : J { override func Name(value: Int): String = "K $value"; func Own(): String = Name(1) }
        class C : I, K
        func Main() {
            let I: I = C()
            Print("${I.All()}, ${I.Name(3)} ${I.Count}")
            Print("${C().Each()}, ${C().Own()}, ${J.Name(1)} ${J.Count}")
        }
        """,
        """
        K 1 K 2 11, K 3 11
        K 1 11, K 1, IStaticDeck 1 52

        """,
        WithLibrary);

    /// <summary>
    /// The use tells the two kinds apart in an interface of a library too, whatever the order of those that it extends is.
    /// </summary>
    [Fact]
    public Task MembersOfBothKindsInALibrary_AreToldApartByTheUse() => AssertRunsAsync(
        """
        class C : IStaticAndObjectPile, IObjectAndStaticPile
        interface I : IObjectAndStaticPile
        func Main() {
            let first: IStaticAndObjectPile = C()
            let last: IObjectAndStaticPile = C()
            Print("${first.Count} ${first.Name(1)}, ${last.Count} ${last.Name(1)}")
            Print("${IStaticAndObjectPile.Count} ${IStaticAndObjectPile.Name(1)}, ${IObjectAndStaticPile.Count} ${IObjectAndStaticPile.Name(1)}, ${I.Count}")
        }
        """,
        """
        11 IObjectPile 1, 11 IObjectPile 1
        52 IStaticDeck 1, 52 IStaticDeck 1, 52

        """,
        WithLibrary);

    /// <summary>
    /// The name alone means a property and not a method, and a call the method (rule 4.9.1).
    /// </summary>
    [Fact]
    public Task StaticPropertyAndMethodOfUnrelatedInterfaces_AreToldApartByTheUse() => AssertRunsAsync(
        """
        interface Counter { func Count(): Int = 3 }
        interface I : IStaticDeck, Counter { func All(): String = "$Count ${Count()}" }
        class C : I
        func Main() { Print("${C().All()} ${I.Count}") }
        """,
        "52 3 52\n",
        WithLibrary);

    /// <summary>
    /// A static member hides another one also if no program can use it (rule 4.17.6).
    /// </summary>
    [Fact]
    public void StaticMemberHiddenByAVirtualOne_IsNotUsed() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IVirtualDeck, IStaticDeck { func T() { Count; Name(1) } }
        interface J : IStaticDeck, IVirtualDeck
        func Main() {
            IVirtualDeck.Count; I.Count; J.Count
            IVirtualDeck.Name(1); I.Name(1); J.Name(1)
        }
        """,
        "SILK2069 1:54: 'IVirtualDeck.Count' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 1:61: 'IVirtualDeck.Name' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 4:18: 'IVirtualDeck.Count' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 4:27: 'IVirtualDeck.Count' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 4:36: 'IVirtualDeck.Count' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 5:18: 'IVirtualDeck.Name' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 5:29: 'IVirtualDeck.Name' cannot be used from Silk because it can only be called through a type parameter",
        "SILK2069 5:40: 'IVirtualDeck.Name' cannot be used from Silk because it can only be called through a type parameter");

    /// <summary>
    /// A static member hides one that is not static in the interface that its own extends, in each use of an interface. A class
    /// has the hidden one.
    /// </summary>
    [Fact]
    public Task StaticMemberThatHidesOneThatIsNot_IsUsed() => AssertRunsAsync(
        """
        interface I : IStaticOverPile { func All(): String = "$Count ${Name(1)}" }
        class C : I
        func Main() {
            let I: I = C()
            Print("${I.All()}, ${I.Count} ${I.Name(2)}, ${C().Count} ${C().Name(3)}")
            Print("${IPileBeforeStatic.Count} ${IPileBeforeStatic.Name(4)}")
        }
        """,
        """
        12 IStaticOverPile 1, 12 IStaticOverPile 2, 11 IObjectPile 3
        12 IStaticOverPile 4

        """,
        WithLibrary);

    /// <summary>
    /// An interface can override a member that a static one hides only explicitly, and run it on <c>super</c>.
    /// </summary>
    [Fact]
    public Task MemberHiddenByAStaticOne_IsOverriddenExplicitly() => AssertRunsAsync(
        """
        interface I : IStaticOverPile, ICountedPile {
            override func IObjectPile.Name(value: Int): String = "I, ${super.Name(value)}"
            override var IObjectPile.Count: Int get() = super.Count + 1
        }
        class C : I { override let ICountedPile.Count: Int = 5 }
        func Main() {
            let pile: IObjectPile = C()
            Print("${pile.Name(1)} ${pile.Count} ${(C() as ICountedPile).Count} ${I.Count}")
        }
        """,
        "I, IObjectPile 1 12 5 12\n",
        WithLibrary);

    /// <summary>
    /// An override in an unrelated interface comes before the static member, also where that hides what it overrides.
    /// </summary>
    [Fact]
    public Task OverrideInAnUnrelatedInterface_ComesBeforeAStaticMember() => AssertRunsAsync(
        """
        interface K : IObjectPile {
            override func Name(value: Int): String = "K $value"
            override var Count: Int get() = 30
        }
        interface I : K, IStaticOverPile { func All(): String = "$Count ${Name(1)}" }
        class C : I
        func Main() {
            let I: I = C()
            Print("${I.All()}, ${I.Count} ${I.Name(2)}")
        }
        """,
        "30 K 1, 30 K 2\n",
        WithLibrary);

    /// <summary>
    /// A static overload comes before those of the interface that its own extends (rule 4.17.6), also where another interface has
    /// such a pair, whose overloads that are not static would come before it.
    /// </summary>
    [Fact]
    public Task StaticOverload_ComesBeforeThoseOfTheExtendedInterface() => AssertRunsAsync(
        """
        interface I : IStaticShortReel { func One(): String = Spin(1) }
        interface J : IStaticShortReel, IStaticLongReel { func Both(): String = Spin(1) }
        interface K : IStaticShortReel, ILongReel { func Mixed(): String = Spin(1) }
        class C : I, J, K
        func Main() {
            let J: J = C()
            Print("${C().One()}, ${J.Both()}, ${J.Spin(2)}, ${C().Mixed()}")
        }
        """,
        "IStaticShortReel 1, IStaticShortReel 1, IStaticShortReel 2, ILongReel 1\n",
        WithLibrary);

    [Fact]
    public void MemberHiddenByAStaticOne_IsNotUsedOnAValueOfAnInterface() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IObjectPile, IStaticOverPile
        func Use(i: I, last: IPileBeforeStatic) {
            i.Count; i.Name(1)
            last.Count; last.Name(1)
        }
        func Main() { }
        """,
        "SILK2072 3:7: 'I.Count' is static; use it through the type 'I'",
        "SILK2072 3:16: 'I.Name' is static; use it through the type 'I'",
        "SILK2072 4:10: 'IPileBeforeStatic.Count' is static; use it through the type 'IPileBeforeStatic'",
        "SILK2072 4:22: 'IStaticOverPile.Name' is static; use it through the type 'IStaticOverPile'");

    /// <summary>
    /// An interface may override the member that hides a static one.
    /// </summary>
    [Fact]
    public Task MemberThatHidesAStaticOne_IsOverridden() => AssertRunsAsync(
        """
        interface I : IObjectDeck {
            override var Count: Int get() = 6
            override func Name(value: Int): String = "I $value"
        }
        class C : I
        func Main() { Print("${C().Count} ${C().Name(1)}") }
        """,
        "6 I 1\n",
        WithLibrary);

    [Fact]
    public void WrongUse_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IStaticDeck { func T() { self.Count; self.Name(1) } }
        interface J : I { func T2() { super<I>.Count; super<I>.Name(1) } }
        interface K : IObjectDeck
        class C : I
        func Use(i: I) { i.Count; i.Name(1) }
        func Main() {
            I.Count = 1; I.Count(1); I.Name; I.Name(""); I.Nope; I.Nope()
            K.Count; K.Name(1)
            C.Count; C.Name(1)
        }
        """,
        "SILK2072 1:45: 'I.Count' is static; use it through the type 'I'",
        "SILK2072 1:57: 'I.Name' is static; use it through the type 'I'",
        "SILK2072 2:40: 'I.Count' is static; use it through the type 'I'",
        "SILK2072 2:56: 'I.Name' is static; use it through the type 'I'",
        "SILK2072 5:20: 'I.Count' is static; use it through the type 'I'",
        "SILK2072 5:29: 'I.Name' is static; use it through the type 'I'",
        "SILK2085 7:7: Cannot assign to 'IStaticDeck.Count' because it has no setter",
        "SILK2058 7:20: 'Count' is a property of type 'Int' and cannot be called",
        "SILK2084 7:32: 'IStaticDeck.Name' is a method and must be called",
        "SILK2007 7:45: Argument for parameter 'value' of 'IStaticDeck.Name': cannot convert type 'String' to 'Int'",
        "SILK2065 7:52: The type 'I' has no member named 'Nope'",
        "SILK2065 7:60: The type 'I' has no member named 'Nope'",
        "SILK2067 8:7: 'K.Count' is not static; use it through a value of type 'K'",
        "SILK2067 8:16: 'IObjectDeck.Name' is not static; use it through a value of type 'IObjectDeck'",
        "SILK2065 9:7: The type 'C' has no member named 'Count'",
        "SILK2065 9:16: The type 'C' has no member named 'Name'");

    /// <summary>
    /// The static members of the same name from unrelated interfaces are ambiguous, also in an interface of a library.
    /// </summary>
    [Fact]
    public void StaticMemberOfUnrelatedInterfaces_IsAmbiguous() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IStaticDeck, IStaticPile, IOtherStaticDeck { func T() { Count } }
        func Main() { I.Count; I.Name(1); IStaticPiles.Count }
        """,
        "SILK2350 1:71: 'Count' is ambiguous between 'IStaticDeck.Count' and 'IStaticPile.Count'; use it through one of these interfaces",
        "SILK2350 2:17: 'Count' is ambiguous between 'IStaticDeck.Count' and 'IStaticPile.Count'; use it through one of these interfaces",
        "SILK2056 2:26: The call to 'IStaticDeck.Name' is ambiguous between 2 overloads",
        "SILK2350 2:48: 'Count' is ambiguous between 'IStaticDeck.Count' and 'IStaticPile.Count'; use it through one of these interfaces");

    [Fact]
    public void AmbiguousStaticMember_HasNoAdviceWhereAParameterHidesTheInterfaces() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : Warehouse.IShelf, Warehouse.IRack
        func F(Warehouse: Int) { I.Count }
        func Main() { }
        """,
        "SILK2350 2:28: 'Count' is ambiguous between 'Warehouse.IShelf.Count' and 'Warehouse.IRack.Count'");

    /// <summary>
    /// A name that is ambiguous between static properties does not mean their type as well (rule 6.26.3).
    /// </summary>
    [Theory]
    [InlineData("Monday")]
    [InlineData("Nope")]
    public void AmbiguousStaticPropertyWithTheNameOfItsType_DoesNotMeanTheType(string member) => AssertDiagnostics(
        WithLibrary,
        $"interface I : IStaticPile, IStaticDay {{ func T() {{ DayOfWeek.{member} }} }}\nfunc Main() {{ }}",
        "SILK2350 1:52: 'DayOfWeek' is ambiguous between 'IStaticPile.DayOfWeek' and 'IStaticDay.DayOfWeek'; use it through one of these interfaces");

    /// <summary>
    /// An interface inherits the static members of those it extends, so it cannot hide one, not even with an
    /// override of a member that the static one hides (rule 4.9.4). A class does not.
    /// </summary>
    [Fact]
    public void MemberOfAnInterfaceThatHidesAStaticOne_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IStaticCase { let Count: Int; func Size(); func Name(value: Int): String; func Name(value: Bool): String }
        interface J : IStaticDeck { let Name: String }
        interface K : IStaticOverPile { override let Count: Int; override func Name(value: Int): String }
        class C(let Count: Int) : IStaticDeck { func Name(value: Int): String = "" }
        class D(override let Count: Int) : IStaticOverPile { override func Name(value: Int): String = "" }
        class E : K
        interface L : IStaticOverPile { let Count: Int; func Name(value: Int): String }
        interface M : IStaticOverPile, ICountedPile
        func Main() { I.Count; I.Name(1); J.Name(1); K.Count; K.Name(1) }
        """,
        "SILK2129 1:33: 'Count' would hide the inherited property 'IStaticCase.Count'",
        "SILK2129 1:50: 'Size' would hide the inherited constant 'IStaticCase.Size'",
        "SILK2129 1:63: 'Name' would hide the inherited method 'IStaticCase.Name'",
        "SILK2129 2:33: 'Name' would hide the inherited method 'IStaticDeck.Name'",
        "SILK2129 3:46: 'Count' would hide the inherited property 'IStaticOverPile.Count'",
        "SILK2129 3:72: 'Name' would hide the inherited method 'IStaticOverPile.Name'",
        "SILK2129 7:37: 'Count' would hide the inherited property 'IStaticOverPile.Count'",
        "SILK2129 7:54: 'Name' would hide the inherited method 'IStaticOverPile.Name'",
        "SILK2267 8:32: 'M' inherits 'Count' from both 'IObjectPile' and 'ICountedPile'; implement it explicitly, as 'override var ICountedPile.Count'");

    /// <summary>
    /// An interface that cannot be found may have the member that is meant, static or not.
    /// </summary>
    [Fact]
    public void MissingInterface_MayHaveTheMember() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IStaticDeck, Missing { func T() { Nope; Nope(); Name(""); self.Name(1); self.Count } }
        interface J : IObjectPile, Missing
        func Use(i: I) { i.Name(1); i.Count; J.Name(1) }
        func Main() { I.Nope; I.Nope(); I.Name(""); Print(I.Count) }
        """,
        "SILK2014 1:28: The type 'Missing' could not be found",
        "SILK2014 2:28: The type 'Missing' could not be found");
}
