using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes and structs with a property and an interface method that is named like its accessor, or the reverse, such as
/// <c>X</c> and <c>get_X</c> (rule 4.10.7).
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
    /// Below an <c>abstract</c> .NET class, .NET looks again for each member that no class implements, although the class of the
    /// program does not list the interface. A property that is not virtual does not count.
    /// </summary>
    [Fact]
    public void MemberBelowAnAbstractDotNetClass_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class A : AbstractDefaultRank() { open let Rank: Int = 1 }
            open class B : AbstractDefaultRank() { let Rank: Int = 1 }
            open class C : DefaultRank() { open let Rank: Int = 1 }
            func Main() { }
            """,
            "SILK2330 2:49: The getter of 'A.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'");
}
