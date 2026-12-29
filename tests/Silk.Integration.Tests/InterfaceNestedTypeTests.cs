using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The nested types of .NET interfaces, used through an interface that extends theirs.
/// </summary>
public sealed class InterfaceNestedTypeTests
{
    [Fact]
    public Task NestedTypes_AreUsedThroughAnInterfaceThatExtendsTheirs() => AssertRunsAsync(
        """
        interface I : ICupboard
        interface J : I
        interface K : ITallCupboard
        class C : J
        func Paint(wood: J.Wood): I.Wood = wood
        func Main() {
            Print("${I.Drawer.Size} ${J.Drawer.Size} ${K.Drawer().Depth} ${Paint(.Pine)} ${K.Wood.Oak}")
            let any: Any = J.Drawer()
            let J: J = C()
            Print("${any is I.Drawer} ${any is K.Shelf} ${J.Drawer.Size}")
        }
        """,
        """
        7 7 5 Pine Oak
        true false 7

        """,
        WithLibrary);

    /// <summary>
    /// The name alone comes before a type at the top level inside the interface, and not in its header or in a class that has it.
    /// </summary>
    [Fact]
    public Task NestedTypes_AreUsedByNameAloneInTheInterface() => AssertRunsAsync(
        """
        class Drawer { let Size: Int = 1 }
        interface I : ICupboard { func All(drawer: Drawer = Drawer()): Int = drawer.Depth + Drawer.Size }
        class C : I { func Own(): Int = Drawer().Size }
        func Main() { Print("${C().All()} ${C().Own()}") }
        """,
        "12 1\n",
        WithLibrary);

    /// <summary>
    /// Another header can name them, whatever the order of the types is, and so can an import.
    /// </summary>
    [Fact]
    public Task NestedTypes_AreUsedInHeadersAndImports() => AssertRunsAsync(
        """
        import J.Drawer
        import J.Wood as Timber
        class C : J.Shelf(), K { override func Describe(): String = "C, ${super.Describe()}" }
        struct S : K
        interface K : J.ILock
        interface J : I
        interface I : ICupboard
        func Main() { Print("${C().Describe()} ${S().Turn()} ${Drawer.Size} ${Timber.Oak}") }
        """,
        "C, Shelf ILock 7 Oak\n",
        WithLibrary);

    [Fact]
    public Task HiddenNestedType_IsNotUsed() => AssertRunsAsync(
        """
        interface I : ICupboard, INewCupboard
        interface J : IChest, ICupboard { override let Drawer: Int; func T(): String = "$Drawer ${J.Drawer.Size}" }
        class C(override let Drawer: Int) : J
        func Main() {
            let j: J = C(3)
            Print("${I.Drawer.Size} ${j.Drawer} ${j.T()}")
        }
        """,
        "70 3 3 7\n",
        WithLibrary);

    /// <summary>
    /// A member of an unrelated interface comes before the type where it can be meant: a method in a call, and also a property on
    /// a value with the name of its type.
    /// </summary>
    [Fact]
    public Task MemberBesideANestedType_ComesFirst() => AssertRunsAsync(
        """
        interface Maker { func Drawer(): Int = 1; func Wood(size: Int): Int = size }
        interface I : ICupboard, Maker { func All(): String = "${Drawer()} ${Wood(2)} ${Drawer.Size}" }
        interface J : ICupboard, IStaticChest { func All(): String = "${Shelf(3)} ${Shelf().Describe()} ${J.Shelf(4)} ${J.Shelf.Equals(5, 5)}" }
        interface K : ICupboard, IChest
        class C : I
        class D : J
        class E : K
        func Main() {
            let I: I = C()
            let K: K = E()
            Print("${I.All()}, ${I.Drawer()} ${I.Wood(5)} ${I.Drawer.Size}, ${D().All()}, ${K.Drawer}")
        }
        """,
        "1 2 7, 1 5 7, IStaticChest 3 Shelf IStaticChest 4 true, 46\n",
        WithLibrary);

    /// <summary>
    /// It does so whichever of the two a C# interface lists first.
    /// </summary>
    [Fact]
    public Task MemberBesideANestedTypeInACSharpInterface_ComesFirst() => AssertRunsAsync(
        """
        interface I : ICupboardChest
        class C : I, IChestCupboard
        func Use(a: ICupboardChest, b: IChestCupboard, i: I): String
            = "${a.Drawer} ${b.Drawer} ${i.Drawer}, ${a.Pouch} ${b.Pouch} ${i.Pouch}, ${a.Wood()} ${b.Wood()} ${i.Wood()}"
        func Main() {
            let ICupboardChest: ICupboardChest = C()
            Print("${Use(C(), C(), C())}, ${ICupboardChest.Drawer} ${ICupboardChest.Drawer.Equals(46)} ${ICupboardChest.Wood()}")
            Print("${IChestCupboard.Drawer.Size} ${IChestCupboard.Wood.Oak}")
        }
        """,
        "46 46 46, 47 47 47, 48 48 48, 46 true 48\n7 Oak\n",
        WithLibrary);

    /// <summary>
    /// An import finds the type beside a member of any kind of an unrelated interface, as a type annotation does.
    /// </summary>
    [Theory]
    [InlineData("ICupboardChest.Drawer")]
    [InlineData("IChestCupboard.Drawer")]
    [InlineData("ICupboardChest.Wood")]
    [InlineData("IChestCupboard.Wood")]
    [InlineData("IStaticChestCupboard.Drawer")]
    [InlineData("IStaticChestCupboard.Shelf")]
    public Task ImportOfATypeBesideAMember_FindsTheType(string name) => AssertRunsAsync(
        $$"""
        import System.{{name}} as Imported
        func Use(value: {{name}}): Imported = value
        func Main() { Print("runs") }
        """,
        "runs\n",
        WithLibrary);

    [Fact]
    public void GenericTypeBesideAMember_IsFoundUnlessItIsHidden() => AssertDiagnostics(
        WithLibrary,
        """
        import System.IChestCupboard.Pouch as A
        import System.IStaticChestCupboard.Pouch as B
        import System.IOpenCupboard.Pouch as C
        func Use(a: A, b: B, c: IStaticChestCupboard.Pouch, d: IOpenCupboard.Pouch) { }
        func Main() { }
        """,
        "SILK2080 3:29: Cannot import 'System.IOpenCupboard.Pouch': it is a member of the type 'IOpenCupboard', and only types and namespaces can be imported",
        "SILK2015 4:13: A generic type is not yet supported by the compiler",
        "SILK2015 4:19: A generic type is not yet supported by the compiler",
        "SILK2015 4:25: A generic type is not yet supported by the compiler",
        "SILK2014 4:56: The type 'IOpenCupboard.Pouch' could not be found");

    [Fact]
    public void WrongUseBesideAMember_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        func Use(a: ICupboardChest, b: IChestCupboard) { a.Wood; b.Wood; a.Shelf; a.Drawer.Size }
        func Name(a: ICupboardChest.Pouch, b: IChestCupboard.Pouch) { }
        func Main() { ICupboardChest.Drawer; IChestCupboard.Drawer }
        """,
        "SILK2084 1:52: 'IChest.Wood' is a method and must be called",
        "SILK2084 1:60: 'IChest.Wood' is a method and must be called",
        "SILK2072 1:68: 'ICupboardChest.Shelf' is static; use it through the type 'ICupboardChest'",
        "SILK2065 1:84: The type 'Int' has no member named 'Size'",
        "SILK2015 2:14: A generic type is not yet supported by the compiler",
        "SILK2015 2:39: A generic type is not yet supported by the compiler",
        "SILK2064 3:15: 'ICupboardChest.Drawer' is a type and cannot be used as a value",
        "SILK2064 3:38: 'IChestCupboard.Drawer' is a type and cannot be used as a value");

    /// <summary>
    /// An override hides nothing but what it overrides, also in an interface of another Silk assembly.
    /// </summary>
    [Fact]
    public async Task OverrideInAnotherSilkAssembly_HidesNoOtherMember()
    {
        using var library = new SilkLibrary(
            "Rooms",
            """
            namespace Rooms
            public interface Maker { func Drawer(): Int; let Wood: Int; func Points(): Int }
            public interface I : ICupboard, IScore, Maker {
                override func Drawer(): Int = 1
                override var Wood: Int get() = 2
                override func Points(): Int = 3
            }
            func Main() { }
            """,
            WithLibrary);
        await AssertRunsAsync(
            """
            import Rooms
            interface J : I { func All(): String = "${Drawer.Size} ${Wood} ${J.Wood.Oak} $Points ${Points()}" }
            class C : J
            func Main() { Print("${C().All()} ${I.Drawer.Size}") }
            """,
            "7 2 Oak 1 3 7\n",
            library.Options);
    }

    [Fact]
    public void WrongUse_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : ICupboard { func T(pouch: Pouch) { Pouch; Pouch(); I.Pouch } }
        class C : ICupboard { func T() { Drawer.Size } }
        struct S : ICupboard
        interface J : IOpenCupboard
        func Use(i: I, x: C.Drawer, y: S.Drawer, z: J.Drawer, pouch: I.Pouch) { i.Drawer }
        func Main() { C.Drawer.Size; I.Drawer; J.Drawer.Size }
        """,
        "SILK2015 1:41: A generic type is not yet supported by the compiler",
        "SILK2068 1:50: 'ICupboard.Pouch' needs generic types, which is not yet supported by the compiler",
        "SILK2068 1:57: 'ICupboard.Pouch' needs generic types, which is not yet supported by the compiler",
        "SILK2068 1:68: 'ICupboard.Pouch' needs generic types, which is not yet supported by the compiler",
        "SILK2001 2:34: The name 'Drawer' does not exist in the current context",
        "SILK2014 5:19: The type 'C.Drawer' could not be found",
        "SILK2014 5:32: The type 'S.Drawer' could not be found",
        "SILK2014 5:45: The type 'J.Drawer' could not be found",
        "SILK2015 5:62: A generic type is not yet supported by the compiler",
        "SILK2072 5:75: 'I.Drawer' is static; use it through the type 'I'",
        "SILK2065 6:17: The type 'C' has no member named 'Drawer'",
        "SILK2064 6:30: 'I.Drawer' is a type and cannot be used as a value",
        "SILK2067 6:42: 'J.Drawer' is not static; use it through a value of type 'J'");

    /// <summary>
    /// An interface inherits the types, so it cannot declare a member of the name. A class does not.
    /// </summary>
    [Fact]
    public void MemberOfAnInterfaceThatHidesAType_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : ICupboard { func Drawer(): Int; let Wood: Int; func Pouch(); func T(drawer: Drawer) { I.Drawer.Size; self.Drawer() } }
        interface J : I { func U(drawer: J.Drawer) { J.Drawer.Size } }
        class C(let Wood: Int) : ICupboard { func Drawer(): Int = 1; class Pouch }
        func Main() { }
        """,
        "SILK2129 1:32: 'Drawer' would hide the inherited type 'ICupboard.Drawer'",
        "SILK2129 1:51: 'Wood' would hide the inherited type 'ICupboard.Wood'",
        "SILK2129 1:67: 'Pouch' would hide the inherited type 'ICupboard.Pouch'");

    [Fact]
    public void NestedTypeOfUnrelatedInterfaces_IsAmbiguous() => AssertDiagnostics(
        WithLibrary,
        """
        import I.Drawer
        interface I : ICupboard, IBureau { func T(drawer: Drawer) { Drawer.Size } }
        interface J : ICupboard, IStaticChest { func T(drawer: J.Drawer) { J.Drawer.Size; Print(Drawer) } }
        func Use(x: I.Drawer, y: IBureauCupboard.Drawer) { I.Drawer.Size; IBureauCupboard.Drawer() }
        func Main() { }
        """,
        "SILK2350 1:10: 'Drawer' is ambiguous between 'System.ICupboard.Drawer' and 'System.IBureau.Drawer'; use it through one of these interfaces",
        "SILK2083 2:51: The type name 'Drawer' is ambiguous between 'System.ICupboard.Drawer' and 'System.IBureau.Drawer'; write the full name",
        "SILK2083 2:61: The type name 'Drawer' is ambiguous between 'System.ICupboard.Drawer' and 'System.IBureau.Drawer'; write the full name",
        "SILK2350 3:70: 'Drawer' is ambiguous between 'ICupboard.Drawer' and 'IStaticChest.Drawer'; use it through one of these interfaces",
        "SILK2350 4:15: 'Drawer' is ambiguous between 'ICupboard.Drawer' and 'IBureau.Drawer'; use it through one of these interfaces",
        "SILK2350 4:42: 'Drawer' is ambiguous between 'ICupboard.Drawer' and 'IBureau.Drawer'; use it through one of these interfaces",
        "SILK2350 4:54: 'Drawer' is ambiguous between 'ICupboard.Drawer' and 'IBureau.Drawer'; use it through one of these interfaces",
        "SILK2350 4:83: 'Drawer' is ambiguous between 'ICupboard.Drawer' and 'IBureau.Drawer'; use it through one of these interfaces");

    /// <summary>
    /// A header that needs a type which the interface would inherit from itself has no answer.
    /// </summary>
    [Theory]
    [InlineData("interface A : ICupboard, A.ILock", "SILK2189 1:26: The base types of 'A' lead back to 'A'")]
    [InlineData("interface A : ICupboard, B.ILock\ninterface B : A", "SILK2189 1:26: The base types of 'A' lead back to 'A'")]
    [InlineData("class C : I.Shelf()\ninterface I : ICupboard, C.Nope", "SILK2189 2:26: The base types of 'I' lead back to 'I'")]
    [InlineData("interface A : B.ILock, ICupboard\ninterface B : A.Nope, ICupboard", "SILK2189 2:15: The base types of 'B' lead back to 'B'")]
    [InlineData("class A : B\ninterface B : A.Nope\nfunc Use(b: B.Nope) { }", "SILK2189 2:15: The base types of 'B' lead back to 'B'")]
    [InlineData("import A.ILock\ninterface A : ICupboard, ILock", "SILK2189 2:26: The base types of 'A' lead back to 'A'")]
    [InlineData("import C.ILock\nclass C : Closet(), ILock", "SILK2189 2:21: The base types of 'C' lead back to 'C'")]
    [InlineData("import C.ILock as Lock\nclass C : Lock, Closet()", "SILK2189 2:11: The base types of 'C' lead back to 'C'")]
    [InlineData("import C.Nope\nclass C : Closet(), Nope", "SILK2189 2:21: The base types of 'C' lead back to 'C'")]
    [InlineData("import D.ILock\nclass D : C(), ILock\nopen class C : Closet()", "SILK2189 2:16: The base types of 'D' lead back to 'D'")]
    [InlineData("import A.ILock as X\nimport B.ILock as Y\ninterface A : ICupboard, Y\ninterface B : ICupboard, X", "SILK2189 4:26: The base types of 'B' lead back to 'B'")]
    [InlineData("interface A : A.X, A.Y", "SILK2189 1:15: The base types of 'A' lead back to 'A'")]
    public void HeaderThatNeedsItself_IsReported(string source, string expected)
        => AssertDiagnostics(WithLibrary, $"{source}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// The error says what was found when the name was looked up, also if an interface on the way loses that because it is on a cycle.
    /// </summary>
    [Theory]
    [InlineData("Pouch", "SILK2015 3:16: A generic type is not yet supported by the compiler")]
    [InlineData("Niche", "SILK2066 3:18: 'Niche' is internal and cannot be used here")]
    public void TypeOfAnInterfaceOnACycle_IsReportedAsWhatItIs(string name, string expected)
        => AssertDiagnostics(
            WithLibrary,
            $"interface I : J\ninterface J : I, ICupboard\nopen class C : I.{name}()\nfunc Main() {{ }}",
            "SILK2189 1:15: The base types of 'I' lead back to 'I'",
            "SILK2189 2:15: The base types of 'J' lead back to 'J'",
            expected);

    [Theory]
    [InlineData("Pouch", "SILK2068 1:10: 'ICupboard.Pouch' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Niche", "SILK2066 1:10: 'Niche' is internal and cannot be used here")]
    public void ImportFromAnInterfaceOnACycle_IsReportedAsWhatItIs(string name, string expected)
        => AssertDiagnostics(
            WithLibrary,
            $"import I.{name}\ninterface I : J\ninterface J : I, ICupboard\nfunc Main() {{ }}",
            expected,
            "SILK2189 2:15: The base types of 'I' lead back to 'I'",
            "SILK2189 3:15: The base types of 'J' lead back to 'J'");

    /// <summary>
    /// A header that would not need itself without another error is not reported for it.
    /// </summary>
    [Theory]
    [InlineData("interface B : Missing, A\ninterface A : B.ILock", "SILK2014 1:15: The type 'Missing' could not be found")]
    [InlineData("import B.ILock\ninterface B : Missing, A\ninterface A : ILock", "SILK2014 2:15: The type 'Missing' could not be found")]
    [InlineData("class C : Missing(), A\ninterface A : C.ILock", "SILK2014 1:11: The type 'Missing' could not be found")]
    [InlineData("interface A : B.ILock, Failed\ninterface B : ICupboard, A\nclass Failed\nclass Failed", "SILK2003 4:7: A symbol named 'Failed' is already defined in this scope")]
    [InlineData("import Foo.ILock\nimport B.ILock\ninterface B : ICupboard, ILock", "SILK2079 1:8: Cannot import 'Foo.ILock': 'Foo' does not exist")]
    [InlineData("import C.ILock\nimport Foo.ILock\nclass C : Closet(), ILock", "SILK2079 2:8: Cannot import 'Foo.ILock': 'Foo' does not exist")]
    [InlineData("import A.N\nimport B.N\ninterface A\ninterface B : N", "SILK2079 1:10: Cannot import 'A.N': 'A.N' does not exist")]
    [InlineData("import B.N\nimport A.N\ninterface A\ninterface B : N", "SILK2079 2:10: Cannot import 'A.N': 'A.N' does not exist")]
    [InlineData("import B.Drawer\nimport C.ILock\nimport B.ILock\ninterface B : Missing\ninterface C : ICupboard, ILock", "SILK2014 4:15: The type 'Missing' could not be found")]
    [InlineData("open class S : S.I { interface I : Typo }", "SILK2014 1:36: The type 'Typo' could not be found")]
    [InlineData("interface I : S.J\nopen class S : I { interface J : Typo }", "SILK2014 2:34: The type 'Typo' could not be found")]
    public void HeaderBesideAnotherError_IsNotReported(string source, string expected)
        => AssertDiagnostics(WithLibrary, $"{source}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// A header can need an import that waits for it, if another one of the name has the type.
    /// </summary>
    [Fact]
    public void ImportOfTheSameNameAsOneThatNeedsTheHeader_IsUsed() => AssertDiagnostics(
        WithLibrary,
        """
        import C.ILock
        import D.ILock
        import C.Nope
        import D.Wood
        class C : Closet(), ILock
        class D : Closet()
        func Main() { Print(C().Turn()) }
        """,
        "SILK2079 3:10: Cannot import 'C.Nope': 'C.Nope' does not exist",
        "SILK2079 4:10: Cannot import 'D.Wood': 'D.Wood' does not exist");

    /// <summary>
    /// An import that waits for the header does not hide a generic type that another one imports.
    /// </summary>
    [Theory]
    [InlineData("import System.ICupboard.Pouch\nimport C.Pouch\ninterface C : ICupboard, Pouch", "SILK2221 3:26: 'C' can list only interfaces, and 'Pouch' is not an interface")]
    [InlineData("import C.Pouch\nimport System.ICupboard.Pouch\ninterface C : ICupboard, Pouch", "SILK2221 3:26: 'C' can list only interfaces, and 'Pouch' is not an interface")]
    [InlineData("import System.ICupboard.Pouch\nimport C.Pouch\nclass C : Closet(), Pouch", "SILK2015 3:21: A generic type is not yet supported by the compiler")]
    public void HeaderThatNamesAnImportedGenericType_IsReported(string source, string expected)
        => AssertDiagnostics(WithLibrary, $"{source}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// An import that a header needs meanwhile is still bound once.
    /// </summary>
    [Fact]
    public void ImportOfATakenNameThatItsOwnHeadersNeed_IsReportedOnce() => AssertDiagnostics(
        WithLibrary,
        """
        import System.Closet.ILock
        import C.ILock
        interface B : ILock
        interface C : ICupboard, B
        func Main() { }
        """,
        "SILK2082 2:10: The name 'ILock' is already imported for 'System.Closet.ILock'; use 'as' to give one of them another name");

    /// <summary>
    /// An interface that cannot be found may have the type that is meant, which only an interface inherits.
    /// </summary>
    [Fact]
    public void MissingInterface_MayHaveTheType() => AssertDiagnostics(
        WithLibrary,
        """
        import I.Nope
        interface I : Missing { func T(drawer: Drawer) { Drawer.Size; Drawer(); I.Drawer.Size } }
        struct S : Missing { func T(drawer: Drawer) { } }
        func Use(drawer: I.Drawer) { I.Drawer(); Nope() }
        func Main() { }
        """,
        "SILK2014 2:15: The type 'Missing' could not be found",
        "SILK2014 3:12: The type 'Missing' could not be found",
        "SILK2014 3:37: The type 'Drawer' could not be found");
}
