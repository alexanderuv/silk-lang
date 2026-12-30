using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes and structs with a property and an interface method that is named like its accessor, or the reverse, such as
/// <c>X</c> and <c>get_X</c>.
/// </summary>
public sealed class AccessorNameTests
{
    /// <summary>
    /// Each of the two members runs through its own interface.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_LeavesTheOtherMemberAlone()
        => AssertRunsAsync(
            """
            interface A { func get_X(): Int = 9; func set_X(v: Int) { Print("A $v") } }
            interface B { var X: Int }
            interface I : A { override func A.get_X(): Int = 8; override func A.set_X(v: Int) { Print("I $v") } }

            open class C : A, B {
                override var X: Int = 1
                override func A.get_X(): Int = super<A>.get_X() + X
                override func A.set_X(v: Int) { Print("C $v") }
            }
            class D : C() { override var X: Int = 2 }
            struct S : A, B {
                override var X: Int = 3
                override func A.get_X(): Int = 7
                override func A.set_X(v: Int) { Print("S $v") }
            }
            class M : A, B {
                override func get_X(): Int = 4
                override func set_X(v: Int) { Print("M $v") }
                override var B.X: Int = 5
            }
            class InClass : I, B { override var X: Int = 6 }
            struct InStruct : I, B { override var X: Int = 6 }

            func Show(a: A, b: B) {
                a.set_X(10)
                Print("${a.get_X()} ${b.X}")
                b.X = 20
                Print("${a.get_X()} ${b.X}")
            }
            func Main() {
                let c = C(); Show(c, c)
                let d = D(); Show(d, d)
                let s: B = S(); Show(s as A, s)
                let m = M(); Show(m, m)
                let i = InClass(); Show(i, i)
                let j: B = InStruct(); Show(j as A, j)
            }
            """,
            """
            C 10
            10 1
            29 20
            C 10
            11 2
            29 20
            S 10
            7 3
            7 20
            M 10
            4 5
            4 20
            I 10
            8 6
            8 20
            I 10
            8 6
            8 20

            """);

    /// <summary>
    /// The base class implements the method, so a property below it is unrelated, also where the class implements the interface
    /// again.
    /// </summary>
    [Fact]
    public Task PropertyBelowAnImplementation_IsUnrelated()
        => AssertRunsAsync(
            """
            interface A { func get_X(): Int; func F(): Int = 0 }
            open class Plain : A { override func get_X(): Int = 9 }
            open class Explicit : A { override func A.get_X(): Int = 8 }
            open class Unlisted { open func get_X(): Int = 7 }
            open class P1 : Plain() { open let X: Int = 1 }
            open class P2 : Plain(), A { open let X: Int = 1 }
            open class P3 : Plain() { open let X: Int = 1; override func F(): Int = 3 }
            open class E1 : Explicit() { open let X: Int = 1 }
            open class E2 : Explicit(), A { open let X: Int = 1 }
            open class E3 : Explicit() { open let X: Int = 1; override func F(): Int = 3 }
            open class U : Unlisted(), A { open let X: Int = 1 }
            func Show(a: A) { Print("${a.get_X()} ${a.F()}") }
            func Main() {
                Show(P1()); Show(P2()); Show(P3())
                Show(E1()); Show(E2()); Show(E3())
                Show(U())
            }
            """,
            "9 0\n9 0\n9 3\n8 0\n8 0\n8 3\n7 0\n");

    /// <summary>
    /// An overridden property is unrelated to the method of a library's class that implements the interface, too.
    /// </summary>
    [Fact]
    public async Task OverriddenPropertyBelowALibrary_DoesNotRunForTheMethod()
    {
        using var library = new SilkLibrary(
            "Shapes",
            """
            namespace Shapes
            public interface G { func get_W(): Any }
            public open class A { open let W: Any = "a" }
            public open class B : A(), G { override func get_W(): Any = "b" }
            func Main() { }
            """);
        await AssertRunsAsync(
            """
            import Shapes
            class C : B() { override let W: Any = "c" }
            class D : B(), G { override let W: Any = "d" }
            func Show(g: G, a: A) { Print("${g.get_W()} ${a.W}") }
            func Main() { let c = C(); Show(c, c); let d = D(); Show(d, d) }
            """,
            "b c\nb d\n",
            library.Options);
    }

    /// <summary>
    /// An override replaces the member of its own kind of a .NET class, not a closer one of the other kind.
    /// </summary>
    [Fact]
    public Task OverrideOfADotNetClass_LeavesTheOtherKindAlone()
        => AssertRunsAsync(
            """
            import System
            class A : RankMethodAndProperty() { override func get_Rank(): Int = 5 }
            class B : RankMethodAndProperty() { override let Rank: Int = 6 }
            class C : RankPropertyAndMethod() { override let Rank: Int = 7 }
            func Show(method: RankMethod, property: RankMethodAndProperty) { Print("${method.get_Rank()} ${property.Rank}") }
            func Main() {
                let a = A(); Show(a, a)
                let b = B(); Show(b, b)
                let c = C(); Print("${c.Other} ${(c as RankProperty).Rank}")
            }
            """,
            "5 2\n1 6\n3 7\n",
            WithLibrary);

    /// <summary>
    /// A .NET base class implements the method although the class or a closer .NET class has a property named like it. .NET would
    /// take the getter.
    /// </summary>
    [Fact]
    public Task MethodOfADotNetClass_ImplementsTheInterface()
        => AssertRunsAsync(
            """
            import System
            interface Own { func get_Rank(): Int }
            class A : RankMethodAndProperty(), IGetsRank, INeedsRank, Own
            open class B : PublicRank(), IGetsRank { open let Rank: Int = 3 }
            class C : PublicRankAndProperty(), IGetsRank
            class D : ExplicitRank(), INeedsRank { let Rank: Int = 3 }
            open class E : IMayRank { open let Rank: Int = 3 }
            open class F : RankProperty(), INeedsRank { override func INeedsRank.get_Rank(): Int = 6 }
            open class G : RankMethod(), IHasRank { override let IHasRank.Rank: Int = 7 }
            func Main() {
                Print("${Ranks.Get(A())} ${Ranks.GetNeeded(A())} ${(A() as Own).get_Rank()} ${A().Rank}")
                Print("${Ranks.Get(B())} ${B().Rank}")
                Print("${Ranks.Get(C())} ${C().Rank}")
                Print("${Ranks.GetNeeded(D())} ${D().Rank}")
                Print("${Ranks.GetOrZero(E())} ${E().Rank}")
                Print("${Ranks.GetNeeded(F())} ${F().Rank}")
                Print("${Ranks.Read(G())} ${G().get_Rank()}")
            }
            """,
            "1 1 1 2\n5 3\n5 2\n5 3\n9 3\n6 1\n7 1\n",
            WithLibrary);

    [Fact]
    public void MemberOfADotNetInterface_IsNotImplementedByTheOtherKind()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IGetsRank { let Rank: Int = 1 }
            struct B : IHasRank { func get_Rank(): Int = 1 }
            class C : RankProperty(), IGetsRank
            class D : FixedRankProperty(), INeedsRank
            class E : RankMethod(), IHasRank
            open class F : ExplicitRank(), INeedsRank { open let Rank: Int = 1 }
            class G : DefaultRank(), IGetsRank { let Rank: Int = 1 }
            func Main() { }
            """,
            "SILK2330 2:27: The getter of 'A.Rank' cannot implement the method 'IGetsRank.get_Rank'; implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 3:28: The method 'B.get_Rank' cannot implement the getter of 'IHasRank.Rank'; implement the property explicitly, as 'override let IHasRank.Rank'",
            "SILK2330 4:27: The getter of 'RankProperty.Rank' cannot implement the method 'IGetsRank.get_Rank'; implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 5:32: The getter of 'FixedRankProperty.Rank' cannot implement the method 'INeedsRank.get_Rank'; implement it explicitly, as 'override func INeedsRank.get_Rank'",
            "SILK2330 6:25: The method 'RankMethod.get_Rank' cannot implement the getter of 'IHasRank.Rank'; implement the property explicitly, as 'override let IHasRank.Rank'",
            "SILK2330 7:54: The getter of 'F.Rank' cannot implement the method 'INeedsRank.get_Rank'; implement it explicitly, as 'override func INeedsRank.get_Rank'",
            "SILK2330 8:42: The getter of 'G.Rank' cannot implement the method 'IGetsRank.get_Rank'; implement it explicitly, as 'override func IGetsRank.get_Rank'");

    /// <summary>
    /// No program can implement these members, so another name is the only way out. A class of .NET cannot be changed.
    /// </summary>
    [Fact]
    public void MemberThatSilkCannotDeclare_NeedsAnotherName()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class A : IRankExtras { open func get_Item(i: Int): Int = i }
            open class B : IHiddenRank { open let Rank: Int = 1; open let Level: Int = 1 }
            open class Base { open func get_Item(i: Int): Int = i }
            class C : Base(), IRankExtras
            class D : A()
            class E : RankExtraMethods(), IRankExtras
            func Main() { }
            """,
            "SILK2330 2:40: The method 'A.get_Item' cannot implement the getter of 'IRankExtras.subscript'; give the method another name",
            "SILK2330 3:39: The getter of 'B.Rank' cannot implement the method 'IHiddenRank.get_Rank'; give the property another name",
            "SILK2330 3:63: The getter of 'B.Level' cannot implement the method 'IHiddenRank.get_Level'; give the property another name",
            "SILK2330 5:19: The method 'Base.get_Item' cannot implement the getter of 'IRankExtras.subscript'; give the method another name",
            "SILK2226 7:31: 'E' cannot implement 'IRankExtras.subscript' because Silk cannot declare indexers yet",
            "SILK2226 7:31: 'E' cannot implement 'IRankExtras.Changed' because Silk cannot declare events yet");

    /// <summary>
    /// Below an <c>abstract</c> class, .NET looks again for each member that no class implements, although the class of the
    /// program does not list the interface. It takes only a virtual member that the class itself declares, and a method that it
    /// did not take in a base class changes nothing.
    /// </summary>
    [Fact]
    public void MemberBelowAnAbstractClass_IsReportedOnce()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class A : AbstractDefaultRank() { open let Rank: Int = 1 }
            abstract class Between : DefaultRank()
            abstract class B : Between() { open let Rank: Int = 1 }
            class C : B() { override let Rank: Int = 2 }
            abstract class Declares : DefaultRank() { open let Rank: Int = 1 }
            class D : Declares() { override let Rank: Int = 2 }
            abstract class NotTaken : DefaultRank() { open func get_Rank(): Int = 4 }
            open class E : NotTaken() { open let Rank: Int = 1 }
            func Main() { }
            """,
            "SILK2330 2:49: The getter of 'A.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 4:41: The getter of 'B.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 7:37: The getter of 'D.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 9:38: The getter of 'E.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'");

    /// <summary>
    /// One explicit implementation is for both accessors. The error of a base class stands for a subclass that lists the interface,
    /// but only if the base class has that too.
    /// </summary>
    [Fact]
    public void MemberBelowAnAbstractClass_IsReportedOnceForAllItsAccessorsAndSubclasses()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class A : AbstractDefaultGrade() { open func get_Grade(): Int = 1; open func set_Grade(v: Int) { } }
            abstract class B : AbstractDefaultRank() { open let Rank: Int = 1 }
            class C : B(), IGetsRank
            abstract class D : AbstractDefaultExtras() { open let Rank: Int = 1 }
            class E : D(), IHiddenRank
            open class F : AbstractDefaultGrade() { open let Rank: Int = 1; open func get_Item(index: Int): Int = index }
            class G : F(), IGetsRank, IRankExtras
            open class H : AbstractInitRank() { open func get_Rank(): Int = 1 }
            open class I : AbstractDefaultExtras() { open func get_Item(index: Int): Int = index }
            func Main() { }
            """,
            "SILK2330 2:51: The method 'A.get_Grade' cannot implement the getter of 'IHasGrade.Grade'; list 'IHasGrade' and implement the property explicitly, as 'override var IHasGrade.Grade'",
            "SILK2330 3:53: The getter of 'B.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 5:55: The getter of 'D.Rank' cannot implement the method 'IHiddenRank.get_Rank'; give the property another name",
            "SILK2330 8:16: The getter of 'F.Rank' cannot implement the method 'IGetsRank.get_Rank'; implement it explicitly, as 'override func IGetsRank.get_Rank'",
            "SILK2330 8:27: The method 'F.get_Item' cannot implement the getter of 'IRankExtras.subscript'; give the method another name",
            "SILK2330 9:47: The method 'H.get_Rank' cannot implement the getter of 'IInitRank.Rank'; give the method another name",
            "SILK2330 10:52: The method 'I.get_Item' cannot implement the getter of 'IRankExtras.subscript'; give the method another name");

    /// <summary>
    /// Between .NET classes, too, .NET looks again only below an <c>abstract</c> one.
    /// </summary>
    [Fact]
    public async Task MemberOfADotNetClassBelowAnAbstractOne_IsReported()
    {
        AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : BelowAbstractExtras(), IRankExtras
            class B : BelowAbstractExtras(), IHiddenRank
            func Main() { }
            """,
            "SILK2226 2:34: 'A' cannot implement 'IRankExtras.subscript' because Silk cannot declare indexers yet",
            "SILK2226 3:34: 'B' cannot implement 'IHiddenRank.get_Rank' because it is not accessible",
            "SILK2226 3:34: 'B' cannot implement 'IHiddenRank.get_Level' because it is not accessible");
        await AssertRunsAsync(
            """
            import System
            class A : BelowDefaultExtras(), IRankExtras
            func Main() { Print(Ranks.At(A())) }
            """,
            "9\n",
            WithLibrary);
    }

    /// <summary>
    /// The method of <c>Implements</c> does not replace the default either, because no class of the program lists the interface.
    /// </summary>
    [Fact]
    public Task MemberThatDotNetDoesNotTake_LeavesTheDefault()
        => AssertRunsAsync(
            """
            import System
            open class A : AbstractDefaultRank() { let Rank: Int = 1 }
            open class B : DefaultRank() { open let Rank: Int = 1 }
            abstract class Declares : DefaultRank() { open let Rank: Int = 1 }
            class C : Declares()
            abstract class Implements : AbstractDefaultRank() { open func get_Rank(): Int = 4 }
            abstract class Between : Implements()
            open class D : Between() { open let Rank: Int = 1 }
            func Main() { Print("${Ranks.Get(A())} ${Ranks.Get(B())} ${Ranks.Get(C())} ${Ranks.Get(D())}") }
            """,
            "9 9 9 9\n",
            WithLibrary);

    /// <summary>
    /// The first class cannot have both members, and the second overrides a property of .NET that has been reported.
    /// </summary>
    [Fact]
    public void MemberThatHasBeenReported_IsNotReportedAgain()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class A : AbstractDefaultProperty() { open let Rank: Int = 1; open func get_Rank(): Int = 2 }
            class B : RankProperty(), IHiddenRank { override let Rank: Int = 7 }
            func Main() { }
            """,
            "SILK2103 2:78: Method 'get_Rank' has the same signature as an accessor of property 'Rank'",
            "SILK2226 3:27: 'B' cannot implement 'IHiddenRank.get_Rank' because it is not accessible");

    /// <summary>
    /// .NET does not tell arrays apart by whether their elements may be null.
    /// </summary>
    [Fact]
    public void ArrayTypes_AreComparedAsDotNetDoes()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Own { func get_Names() = Ranks.Names }
            class A : IListsRanks { let Names = Ranks.Names }
            class B : IListsRanks { let Names = Ranks.NamesOrNull }
            class C : Own { let Names = Ranks.NamesOrNull }
            class D : Own { let Names = "text" }
            func Main() { }
            """,
            "SILK2330 3:29: The getter of 'A.Names' cannot implement the method 'IListsRanks.get_Names'; implement it explicitly, as 'override func IListsRanks.get_Names'",
            "SILK2330 4:29: The getter of 'B.Names' cannot implement the method 'IListsRanks.get_Names'; implement it explicitly, as 'override func IListsRanks.get_Names'",
            "SILK2330 5:21: The getter of 'C.Names' cannot implement the method 'Own.get_Names'; implement it explicitly, as 'override func Own.get_Names'");

    /// <summary>
    /// The advice names the interface as the class can write it.
    /// </summary>
    [Fact]
    public void Interface_IsNamedAsTheProgramCanWriteIt()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Outer {
                interface A { func get_Rank(): Int }
                class Inner : A { let Rank: Int = 1 }
            }
            interface IGetsRank
            class C : Outer.A, System.IGetsRank, IGetsRank { let Rank: Int = 1 }
            func Main() { }
            """,
            "SILK2330 3:27: The getter of 'Inner.Rank' cannot implement the method 'A.get_Rank'; implement it explicitly, as 'override func A.get_Rank'",
            "SILK2330 6:54: The getter of 'C.Rank' cannot implement the method 'Outer.A.get_Rank'; implement it explicitly, as 'override func Outer.A.get_Rank'",
            "SILK2330 6:54: The getter of 'C.Rank' cannot implement the method 'System.IGetsRank.get_Rank'; implement it explicitly, as 'override func System.IGetsRank.get_Rank'");

    /// <summary>
    /// An abstract class of a Silk library can leave members of its interfaces to its subclasses. The error for the member that
    /// .NET would take stands for the missing one, also in subclasses. A member that .NET does not take leaves it missing.
    /// </summary>
    [Fact]
    public void MemberThatALibraryLeavesOut_IsReportedOnce()
    {
        using var library = new SilkLibrary("Shapes", LeavesOut);
        AssertDiagnostics(
            library.Options,
            """
            import Shapes
            open class A : Shape() { open let X: Int = 1; open func get_Y(): Int = 1 }
            open class B : Shape(), Sized { open let X: Int = 1; open func get_Y(): Int = 1 }
            open class C : Shape() { let X: Int = 1; open func get_Y(): Int = 1 }
            abstract class D : Shape() { open let X: Int = 1 }
            class E : D()
            open class F : Hidden() { open let X: Int = 1 }
            class G : Concealed(), Public { let X: Int = 1 }
            func Main() { }
            """,
            "SILK2330 2:35: The getter of 'A.X' cannot implement the method 'Sized.get_X'; list 'Sized' and implement it explicitly, as 'override func Sized.get_X'",
            "SILK2330 2:57: The method 'A.get_Y' cannot implement the getter of 'Sized.Y'; list 'Sized' and implement the property explicitly, as 'override let Sized.Y'",
            "SILK2330 3:42: The getter of 'B.X' cannot implement the method 'Sized.get_X'; implement it explicitly, as 'override func Sized.get_X'",
            "SILK2330 3:64: The method 'B.get_Y' cannot implement the getter of 'Sized.Y'; implement the property explicitly, as 'override let Sized.Y'",
            "SILK2330 4:30: The getter of 'C.X' cannot implement the method 'Sized.get_X'; list 'Sized' and implement it explicitly, as 'override func Sized.get_X'",
            "SILK2330 4:52: The method 'C.get_Y' cannot implement the getter of 'Sized.Y'; list 'Sized' and implement the property explicitly, as 'override let Sized.Y'",
            "SILK2330 5:39: The getter of 'D.X' cannot implement the method 'Sized.get_X'; list 'Sized' and implement it explicitly, as 'override func Sized.get_X'",
            "SILK2198 6:7: 'E' does not implement 'Sized.Y: Int'",
            "SILK2330 7:36: The getter of 'F.X' cannot implement the method 'Shapes.Secret.get_X'; give the property another name",
            "SILK2330 8:37: The getter of 'G.X' cannot implement the method 'Shapes.Private.get_X'",
            "SILK2330 8:37: The getter of 'G.X' cannot implement the method 'Public.get_X'; implement it explicitly, as 'override func Public.get_X'");
    }

    [Fact]
    public async Task MemberThatALibraryLeavesOut_CanBeImplementedExplicitly()
    {
        using var library = new SilkLibrary("Shapes", LeavesOut);
        await AssertRunsAsync(
            """
            import Shapes
            open class A : Shape(), Sized {
                open let X: Int = 1
                override func Sized.get_X(): Int = 2
                open func get_Y(): Int = 3
                override let Sized.Y: Int = 4
            }
            func Main() {
                let a = A()
                let sized: Sized = a
                Print("${a.X} ${sized.get_X()} ${a.get_Y()} ${sized.Y}")
            }
            """,
            "1 2 3 4\n",
            library.Options);
    }

    private const string LeavesOut =
        """
        namespace Shapes
        public interface Sized { func get_X(): Int; let Y: Int }
        public abstract class Shape : Sized
        internal interface Secret { func get_X(): Int = 9 }
        public abstract class Hidden : Secret
        internal interface Private { func get_X(): Int }
        public interface Public { func get_X(): Int }
        public abstract class Concealed : Private
        func Main() { }
        """;
}
