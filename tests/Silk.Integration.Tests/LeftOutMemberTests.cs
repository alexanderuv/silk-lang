using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The interface members that an abstract class of a Silk library leaves to its subclasses. A class of
/// another assembly extends it as one of the same program does.
/// </summary>
public sealed class LeftOutMemberTests
{
    [Fact]
    public Task Override_NeedsNoInterfaceInTheHeader() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int }
        public abstract class A : I
        """,
        """
        class C : A() { override func F(): Int = 1 }
        func Main() { let i: I = C(); Print(i.F()) }
        """,
        """
        1

        """);

    [Fact]
    public Task Property_IsOverridden() => AssertRunsWithLibraryAsync(
        """
        public interface I { let P: Int; var Q: String }
        public abstract class A : I { func Show() { Q = Q + "!"; Print("$P $Q") } }
        """,
        """
        class C : A() { override let P: Int = 1; override var Q: String = "q" }
        class D(override let P: Int) : A() { override var Q: String get() = "g" set(value) { Print("set $value") } }
        func Main() { C().Show(); D(4).Show(); let i: I = D(5); Print(i.P) }
        """,
        """
        1 q!
        set g!
        4 g
        5

        """);

    [Fact]
    public Task SetterThatAnInterfaceAdds_IsOverridden() => AssertRunsWithLibraryAsync(
        """
        public interface T { let P: Int }
        public interface M : T { override var P: Int }
        public abstract class A : T { func G() = P }
        public abstract class B : A(), M { func H() { P += 1; Print((self as T).P) } }
        """,
        """
        class C : B() { override var P: Int = 5 }
        func Main() { C().H(); Print(C().G()) }
        """,
        """
        6
        5

        """);

    [Fact]
    public Task StructArgument_AndOverloads() => AssertRunsWithLibraryAsync(
        """
        public struct S(let X: Int)
        public interface I { func F(s: S): S; func F(x: Int): Int }
        public abstract class A : I { func G() = F(S(2)).X + F(1) }
        """,
        """
        open class C : A() { override func F(s: S) = S(s.X * 10); override func F(x: Int) = x }
        class D : C() { override func F(x: Int) = 100 }
        func Main() { Print(C().G()); Print(D().G()); let i: I = C(); Print(i.F(S(3)).X) }
        """,
        """
        21
        120
        30

        """);

    [Fact]
    public Task DefaultArguments_ComeFromTheInterface() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(x: Int = 5, s: String = "a"): String }
        public abstract class A : I { func G() = F() }
        """,
        """
        class C : A() { override func F(x: Int, s: String) = "$x$s" }
        func Main() { Print(C().G()); Print(C().F(1)); let a: A = C(); Print(a.F(2)) }
        """,
        """
        5a
        1a
        2a

        """);

    [Fact]
    public Task MoreSpecificType_IsOverriddenFurther() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any; let P: Any }
        public abstract class A : I { func G() = "${F()} $P" }
        """,
        """
        open class C : A() { override func F(): String = "s"; override let P: String = "p" }
        class D : C() { override func F(): String = "d" }
        func Main() { Print(C().G()); Print(D().G()); Print(C().F().Length + C().P.Length); let i: I = D(); Print(i.F()) }
        """,
        """
        s p
        d p
        2
        d

        """);

    [Fact]
    public Task MoreSpecificTypeInTheLibrary_IsOverriddenFurther() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any; let P: Any }
        public abstract class A : I { func G() = "${F()} $P" }
        public abstract class M : A() { override func F(): String = "m" }
        """,
        """
        class C : M() { override let P: Any = 3 }
        class D : M() { override func F() = super.F() + "!"; override let P: String = "p" }
        func Main() { Print(C().G()); Print(D().G()); let m: M = D(); Print(m.F().Length) }
        """,
        """
        m 3
        m! p
        2

        """);

    /// <summary>
    /// The interfaces declare the members with different types. One member of the class implements both, also where a subclass
    /// lists the second interface.
    /// </summary>
    [Fact]
    public Task TwoInterfaces_AreImplementedByTheMoreSpecificType() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any; let P: Any }
        public interface K { func F(): String; let P: String }
        public abstract class A : I, K
        public abstract class First : I { func G() = "${(self as I).F()} ${(self as I).P}" }
        public abstract class Second : First(), K
        """,
        """
        class C : A() { override func F(): String = "c"; override let P: String = "p" }
        class D : Second() { override func F(): String = "d"; override let P: String = "q" }
        func Main() { Show(C(), C()); Show(D(), D()); Print(D().G()) }
        func Show(i: I, k: K) { Print("${i.F()} ${k.F().Length} ${i.P} ${k.P.Length}") }
        """,
        """
        c 1 p 1
        d 1 q 1
        d q

        """);

    [Fact]
    public Task InterfaceThatTheSubclassAdds_IsImplementedToo() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any }
        public abstract class A : I
        """,
        """
        interface K { func F(): String }
        class C : A(), K { override func F(): String = "c" }
        class D : A(), K, I { override func I.F(): Any = 1; override func F(): String = "d" }
        func Main() { Show(C(), C()); Show(D(), D()); Print(D().F()) }
        func Show(i: I, k: K) { Print("${i.F()} ${k.F()}") }
        """,
        """
        c c
        1 d
        d

        """);

    [Fact]
    public Task AbstractClassBetween_MayImplementSome() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int; func G(): Int }
        public abstract class A : I
        public abstract class B : A() { override func F() = 1 }
        """,
        """
        abstract class Own : A() { override func F() = 10; func Sum() = F() + G() }
        class C : Own() { override func G() = 20 }
        open class D : B() { override func G() = 2 }
        class E : D() { override func F() = 3; override func G() = super.G() + 5 }
        func Main() { Print(C().Sum()); Show(C()); Show(D()); Show(E()) }
        func Show(i: I) { Print("${i.F()} ${i.G()}") }
        """,
        """
        30
        10 20
        1 2
        3 7

        """);

    [Fact]
    public Task AbstractOverride_LeavesOutTheMemberAgain() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any }
        public abstract class A : I { func G() = (self as I).F() }
        public abstract class B : A() { abstract override func F(): String }
        """,
        """
        class C : B() { override func F() = "c" }
        abstract class D : A() { abstract override func F(): String }
        class E : D() { override func F() = "e" }
        func Main() { Print(C().G()); Print(E().G()); Print(C().F().Length + E().F().Length) }
        """,
        """
        c
        e
        2

        """);

    [Fact]
    public Task ExplicitImplementation_LeavesThePublicMemberAlone() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int; let P: Int }
        public abstract class A : I { func G() = "${(self as I).F()} ${(self as I).P}" }
        """,
        """
        open class C : A(), I { override func I.F(): Int = 1; override let I.P: Int = 2 }
        class D : C(), I { override func F(): Int = 3; override let P: Int = 4 }
        class E : C(), I { override func I.F(): Int = 5 }
        open class U : C() { open func F(): Int = 6; let P: String = "u" }
        class V : U() { override func F(): Int = 8 }
        func Main() { Print(C().G()); Print(D().G()); Print(E().G()); Print(U().G()); Print(V().G()); Print("${V().F()} ${V().P}") }
        """,
        """
        1 2
        3 4
        5 2
        1 2
        1 2
        8 u

        """);

    [Fact]
    public Task ExplicitImplementationInTheLibrary_IsReplaced() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int }
        public abstract class A : I { func G() = (self as I).F() }
        public open class C : A(), I { override func I.F(): Int = 1 }
        """,
        """
        class D : C(), I { override func F(): Int = 3 }
        class E : C(), I { override func I.F(): Int = 5 }
        open class U : C() { open func F(): Int = 6 }
        func Main() { Print("${C().G()} ${D().G()} ${E().G()} ${U().G()} ${U().F()}") }
        """,
        """
        1 3 5 1 6

        """);

    [Fact]
    public Task DefaultOfAnotherInterface_ImplementsTheMember() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int; let P: Int }
        public abstract class A : I { func G() = "${(self as I).F()} ${(self as I).P}" }
        public interface J : I { override func F(): Int = 10; override var P: Int get() = 11 }
        public open class L : A(), J
        """,
        """
        interface K : J { override func F(): Int = 20 }
        open class C : A(), J
        class D : C(), K
        class E : C() { override func F() = 30 }
        class M : L(), K
        class N : L(), J { override func F() = 40 }
        class O : L(), I { override func I.F() = 50 }
        func Main() { Print(C().G()); Print(D().G()); Print(E().G()); Print(M().G()); Print(N().G()); Print(O().G()) }
        """,
        """
        10 11
        20 11
        30 11
        20 11
        40 11
        50 11

        """);

    [Fact]
    public Task InterfaceThatTakesADefaultAway_LeavesTheMemberOutAgain() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int }
        public abstract class A : I { func G() = (self as I).F() }
        public interface J : I { override func F(): Int = 10 }
        public interface K : J { override func F(): Int }
        public open class C : A(), J
        public abstract class D : C(), K
        """,
        """
        class E : D() { override func F() = 4 }
        abstract class Own : C(), K
        class H : Own() { override func F() = 5 }
        func Main() { Print("${C().G()} ${E().G()} ${H().G()}") }
        """,
        """
        10 4 5

        """);

    /// <summary>
    /// .NET takes the member of the class for every interface member like it, also for the one that has a default.
    /// </summary>
    [Fact]
    public Task MemberLikeAnotherWithADefault_KeepsItApart() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int }
        public interface K { func F(): Int }
        public interface K2 : K { override func F(): Int = 5 }
        public abstract class A : I, K { func G() = "${(self as I).F()} ${(self as K).F()}" }
        public open class L : A(), K2, I { override func I.F(): Int = 1 }
        """,
        """
        interface K3 : K2 { override func F(): Int = 6 }
        open class C : A(), K2, I { override func I.F(): Int = 2 }
        class D : C(), K3
        class E : C(), K2 { override func F() = 9 }
        class M : L(), K3
        class N : L(), K2 { override func F() = 8 }
        func Main() { Print(C().G()); Print(D().G()); Print(E().G()); Print(L().G()); Print(M().G()); Print(N().G()) }
        """,
        """
        2 5
        2 6
        2 9
        1 5
        1 6
        1 8

        """);

    /// <summary>
    /// The class inherits an <c>open</c> member that is not specific enough for the interface. <c>super</c> still means that one.
    /// </summary>
    [Fact]
    public Task MemberOfABaseClass_IsOverriddenByTheMoreSpecificOne() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): String; let P: String; var Q: Int }
        public open class O { open func F(): Any = "O"; open let P: Any = "OP"; open let Q: Int = 1 }
        public abstract class A : O(), I { func G() = "${(self as I).F()} ${(self as I).P} ${(self as O).F()} ${(self as I).Q}" }
        """,
        """
        open class C : A() { override func F(): String = "c${super.F()}"; override let P: String = "cp"; override var Q: Int = 5 }
        class D : C() { override func F() = "d" }
        func Main() { Print(C().G()); Print(D().G()) }
        """,
        """
        cO cp cO 5
        d cp d 5

        """);

    [Fact]
    public Task InterfaceThatIsNotPublic_CanBeImplemented() => AssertRunsWithLibraryAsync(
        """
        internal interface I { let P: String; func F(x: Int): Int }
        public abstract class A : I { func G() = "$P ${F(1)}" }
        public open class Outer {
            protected class S
            protected interface I { func F(): S }
            protected abstract class A : I { func G() = F() is S }
        }
        """,
        """
        class C : A() { override let P: String = "p"; override func F(x: Int) = x + 1 }
        class Sub : Outer() {
            private class C : A() { override func F() = S() }
            func G() = C().G()
        }
        func Main() { Print(C().G()); Print(Sub().G()) }
        """,
        """
        p 2
        true

        """);

    /// <summary>
    /// The members have the name of a method of <c>Any</c> or of the class. .NET does not tell the getter of <c>X</c> from the
    /// method <c>get_X</c>, so the class can have only one of them.
    /// </summary>
    [Fact]
    public Task NameThatOnlyTheClassCouldTakeOtherwise_IsOverridden() => AssertRunsWithLibraryAsync(
        """
        public interface I { func ToString(x: Int): String; func Finalize(x: Int): Int; func A(): Int }
        public interface HasX { let X: Int }
        public interface GetX { func get_X(): Int }
        public abstract class A : I { func G() = "${ToString(3)} ${Finalize(4)} ${A()}" }
        public abstract class Both : HasX, GetX { func G() = "${(self as HasX).X} ${(self as GetX).get_X()}" }
        """,
        """
        class C : A() { override func ToString(x: Int) = "t$x"; override func Finalize(x: Int) = x; override func A() = 7 }
        class D : Both(), GetX { override let X: Int = 1; override func GetX.get_X() = 2 }
        func Main() { Print(C().G()); Print(D().G()) }
        """,
        """
        t3 4 7
        1 2

        """);

    [Fact]
    public Task DotNetInterface_IsImplemented() => AssertRunsWithLibraryAsync(
        """
        public abstract class A : System.IDisposable, System.ICloneable { func G() { Dispose(); Print(Clone()) } }
        """,
        """
        class C : A() { override func Dispose() { Print("bye") }; override func Clone() = "c" }
        func Main() { C().G() }
        """,
        """
        bye
        c

        """);

    [Fact]
    public Task MembersOfTheAbstractClass_AreUsed() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int; var P: Int }
        public abstract class A : I
        """,
        """
        class C : A() { override func F() = 1; override var P: Int = 3 }
        abstract class B : A() { func G() = F() + P }
        class D : B() { override func F() = 8; override var P: Int = 1 }
        func Use(a: A) { a.P = a.P + a.F(); a.P += 1; Print(a.P) }
        func Main() { Use(C()); Print(D().G()) }
        """,
        """
        5
        9

        """);

    [Fact]
    public Task CallOnTheAbstractClass_RunsWhatTheInterfaceDoes() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any }
        public interface K { func F(): Any }
        public abstract class A : I
        public abstract class B : A(), I { override func I.F(): Any = "B" }
        public open class P : A() { override func F(): Any = "P" }
        """,
        """
        class C : B(), I { override func I.F(): Any = "C" }
        class D : B(), K { override func K.F(): Any = "K" }
        class E : P(), I { override func I.F(): Any = "E" }
        func Show(a: A) { Print("${a.F()} ${(a as I).F()}") }
        func Main() { Show(C()); Show(D()); Show(E()); Show(P()); Print((D() as K).F()) }
        """,
        """
        C C
        B B
        E E
        P P
        K

        """);

    [Fact]
    public Task MemberOfTwoInterfaces_IsUsedOnTheAbstractClass() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): Int; let P: Any }
        public interface O { func F(): Int; let P: String }
        public abstract class Base : B, O
        """,
        """
        class C : Base() { override func F(): Int = 4; override let P: String = "p" }
        func Use(b: Base) { Print(b.F() + b.P.Length) }
        func Main() { Use(C()) }
        """,
        """
        5

        """);

    /// <summary>
    /// A call finds the members of interfaces after those of the class and its base classes.
    /// </summary>
    [Fact]
    public Task MemberOfTheClass_ComesBeforeTheOneLeftOut() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(x: Int): String; func G(x: Any): String }
        public open class O { func G(x: Int): String = "int" }
        public abstract class A : O(), I { func F(x: Any): String = "any" }
        """,
        """
        class C : A(), I { override func F(x: Int): String = "int"; override func G(x: Any): String = "any" }
        func Use(a: A) { Print("${a.F(1)} ${a.G(1)} ${a.G("")}") }
        func Main() { Use(C()) }
        """,
        """
        any int any

        """);

    [Fact]
    public Task LikeMemberOfAnotherInterface_SaysMoreInTheSubclass() => AssertRunsWithLibraryAsync(
        """
        public interface I { let P: Any; func F(): Any }
        public abstract class A : I
        """,
        """
        interface V { var P: Any; func F(): String }
        abstract class B : A(), V { func G() { P = "$P${F().Length}"; Print(P) } }
        class C : B(), I { override var P: Any = "c"; override func F(): String = "f" }
        func Main() { C().G() }
        """,
        """
        c1

        """);

    [Fact]
    public Task MemberBesideAnExplicitOne_IsThatOfTheClass() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): String }
        public abstract class A : I
        """,
        """
        open class B : A() { override func F() = "B" }
        class C : B(), I { override func F() = "C"; override func I.F() = "Ce" }
        class D : B(), I { override func I.F() = "De"; func G() = "${F()} ${super.F()}" }
        func Main() { Print("${C().F()} ${(C() as I).F()} ${D().F()} ${(D() as I).F()} ${D().G()}") }
        """,
        """
        C Ce B De B B

        """);

    /// <summary>
    /// The library implements one of two members that no one member can implement, so a class may list its interface again.
    /// </summary>
    [Fact]
    public Task InterfaceListedAgain_DoesNotConflictWithTheOneLeftOut() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int; let P: Int }
        public interface K { func F(): String; let P: String }
        public abstract class A : K, I {
            override func I.F(): Int = 3
            override let I.P: Int = 4
            func G() = "${(self as I).F()} ${(self as I).P} ${(self as K).F()} ${(self as K).P}"
        }
        """,
        """
        interface Sub : I { func Own() = 1 }
        abstract class B : A(), I
        abstract class C : A(), Sub
        class D : B(), K { override func K.F() = "d"; override let K.P = "dp" }
        class E : C(), K { override func K.F() = "e"; override let K.P = "ep" }
        func Main() { Print(D().G()); Print(E().G()) }
        """,
        """
        3 4 d dp
        3 4 e ep

        """);

    /// <summary>
    /// A member of the other kind does not implement one that the library implements either.
    /// </summary>
    [Fact]
    public Task MemberNamedLikeAnAccessorOfAKeptOne_IsApart() => AssertRunsWithLibraryAsync(
        """
        public interface I { let P: String; func get_Q(): String; func F(): String }
        public abstract class A : I {
            override let I.P = "p"
            override func I.get_Q() = "q"
            func G() = "${(self as I).P} ${(self as I).get_Q()} ${(self as I).F()}"
        }
        """,
        """
        abstract class B : A() { open func get_P() = "b" }
        class C : B() { override func F() = "f"; override func get_P() = "c" }
        open class D : A() { override func F() = "f"; open let Q = "d" }
        func Main() { Print("${C().G()} ${C().get_P()}"); Print("${D().G()} ${D().Q}") }
        """,
        """
        p q f c
        p q f d

        """);

    /// <summary>
    /// The library implements one member of the interface and leaves out the other. As in one program, the class implements the
    /// first one again only if it lists the interface.
    /// </summary>
    [Fact]
    public Task MemberThatTheLibraryImplements_IsKept() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Int; let P: Int }
        public abstract class A : I { override func I.F(): Int = 1; func G() = "${(self as I).F()} ${(self as I).P}" }
        """,
        """
        interface K { func F(): Any }
        class C : A(), K { override func F(): Any = "k"; override let P = 3 }
        open class D : A() { open func F() = 77; override let P = 4 }
        class E : D() { override func F() = 78 }
        class H : A(), I { override func F() = 8; override let P = 5 }
        func Main() { Print(C().G()); Print("${D().G()} ${D().F()}"); Print("${E().G()} ${E().F()}"); Print(H().G()) }
        """,
        """
        1 3
        1 4 77
        1 4 78
        8 5

        """);

    /// <summary>
    /// The member that a class adds for the interface of its own is apart from the one that its base class has settled.
    /// </summary>
    [Fact]
    public Task AbstractClassBelowAnExplicitImplementation_LeavesOutALikeMember() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): String }
        public interface K { func F(): Any }
        public interface Q { func F(): String }
        public abstract class A : I
        public abstract class B : A(), I { override func I.F(): String = "B" }
        public abstract class C : B(), K
        public abstract class Same : B(), Q
        public abstract class First : K
        public abstract class Both : First(), Q, K { override func K.F(): Any = "Both" }
        """,
        """
        class D : C() { override func F(): Any = "D" }
        class E : Same() { override func F(): String = "E" }
        class G : Both() { override func F(): String = "G" }
        class H : C(), I { override func F(): String = "H" }
        func Main() {
            Print("${(D() as K).F()} ${(D() as I).F()} ${(D() as A).F()} ${(D() as C).F()}")
            Print("${(E() as Q).F()} ${(E() as I).F()} ${(E() as A).F()}")
            Print("${(G() as Q).F()} ${(G() as K).F()} ${(G() as First).F()}")
            Print("${(H() as K).F()} ${(H() as I).F()} ${(H() as A).F()}")
        }
        """,
        """
        D B B D
        E B B
        G Both Both
        H H H

        """);

    /// <summary>
    /// .NET does not tell the method that the class leaves out from the getter of a property, which keeps its
    /// default, or the reverse. It makes no difference which class gets the interface with the default, or another default.
    /// </summary>
    [Fact]
    public Task DefaultNamedLikeTheMember_RunsBesideIt() => AssertRunsWithLibraryAsync(
        """
        public interface P { var W: Any get() = "P" set(value) { Print("P $value") } }
        public interface NeedsMethods { func get_W(): Any; func set_W(value: Any) }
        public abstract class Methods : NeedsMethods { func Get() = (self as NeedsMethods).get_W() }
        public abstract class MethodsAndDefault : NeedsMethods, P

        public interface M { func get_W(): Any = "M"; func set_W(value: Any) { Print("M $value") } }
        public interface NeedsProperty { var W: Any }
        public abstract class Property : NeedsProperty { func Get() = (self as NeedsProperty).W }
        public abstract class PropertyAndDefault : NeedsProperty, M
        """,
        """
        interface P2 : P { override var P.W: Any get() = "P2" set(value) { Print("P2 $value") } }
        interface M2 : M { override func get_W(): String = "M2" }
        class A : Methods(), P, NeedsMethods { override func NeedsMethods.get_W(): Any = "a"; override func NeedsMethods.set_W(value: Any) { Print("a $value") } }
        abstract class Between : Methods(), P2
        class B : Between(), NeedsMethods { override func NeedsMethods.get_W(): Any = "b"; override func NeedsMethods.set_W(value: Any) { Print("b $value") } }
        open class C : MethodsAndDefault(), NeedsMethods { override func NeedsMethods.get_W(): Any = "c"; override func NeedsMethods.set_W(value: Any) { Print("c $value") } }
        class D : C(), P2
        class E : Property(), M, NeedsProperty { override var NeedsProperty.W: Any = "e" }
        open class F : PropertyAndDefault(), NeedsProperty { override var NeedsProperty.W: Any = "f" }
        class G : F(), M2
        func ShowMethods(needed: NeedsMethods, other: P) { other.W = 1; needed.set_W(2); Print("${other.W} ${needed.get_W()}") }
        func ShowProperty(needed: NeedsProperty, other: M) { other.set_W(1); Print("${other.get_W()} ${needed.W}"); needed.W = 2; Print(needed.W) }
        func Main() {
            ShowMethods(A(), A()); ShowMethods(B(), B()); ShowMethods(C(), C()); ShowMethods(D(), D())
            Print(A().Get())
            ShowProperty(E(), E()); ShowProperty(F(), F()); ShowProperty(G(), G())
            Print(E().Get())
        }
        """,
        """
        P 1
        a 2
        P a
        P2 1
        b 2
        P2 b
        P 1
        c 2
        P c
        P2 1
        c 2
        P2 c
        a
        M 1
        M e
        2
        M 1
        M f
        2
        M 1
        M2 f
        2
        e

        """);

    /// <summary>
    /// The same where a class between overrides the member with one of a more specific type, or leaves out such a one again. .NET
    /// still finds the method that the first class has for the member.
    /// </summary>
    [Fact]
    public Task DefaultNamedLikeAMemberWithAMoreSpecificTypeBelow_RunsBesideIt() => AssertRunsWithLibraryAsync(
        """
        public interface M { func get_W(): Any = "M" }
        public interface P { var W: Any get() = "P" set(value) { Print("P $value") } }
        public interface NeedsProperty { let W: Any }
        public interface NeedsText : NeedsProperty { override let W: String }
        internal interface Hidden { let W: Any }
        public interface NeedsMethod { func get_W(): Any }
        public abstract class Property : NeedsProperty
        public abstract class Text : Property() { override let W: String = "text" }
        public abstract class TextLeftOut : Property(), NeedsText
        public abstract class HiddenProperty : Hidden
        public abstract class HiddenText : HiddenProperty() { override let W: String = "hidden" }
        public abstract class Method : NeedsMethod
        public abstract class TextMethod : Method() { override func get_W(): String = "method" }
        """,
        """
        class A : Text(), M
        class B : Text(), M { override let W: String = "b" }
        abstract class Between : TextLeftOut(), M
        class C : Between() { override let W: String = "c" }
        class D : HiddenText(), M
        class E : TextMethod(), P
        func Show(needed: NeedsProperty, other: M) { Print("${needed.W} ${other.get_W()}") }
        func Main() {
            Show(A(), A()); Show(B(), B()); Show(C(), C())
            Print("${D().W} ${(D() as M).get_W()}")
            let e: P = E()
            e.W = 1
            Print("${(E() as NeedsMethod).get_W()} ${e.W}")
        }
        """,
        """
        text M
        b M
        c M
        hidden M
        P 1
        method P

        """);

    /// <summary>
    /// The class leaves out only the members of 'K'. .NET would take the abstract ones for those of 'I' and 'J' as well, although
    /// a base class or an interface implements these explicitly.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_RunsBesideTheMember() => AssertRunsWithLibraryAsync(
        """
        public interface I { let W: Any; func F(): Any }
        public interface J { func F(): Any }
        public interface JF : J { override func J.F(): Any = "j F" }
        public interface K { func get_W(): Any; func F(): Any }
        public open class Root : I { override let I.W: Any = "root W"; override func I.F(): Any = "root F" }
        public abstract class A : Root(), I, JF, K
        """,
        """
        class C : A(), K { override func K.get_W(): Any = "c W"; override func K.F(): Any = "c F" }
        func Main() {
            let i: I = C(); Print("${i.W} ${i.F()}")
            let j: J = C(); Print(j.F())
            let k: K = C(); Print("${k.get_W()} ${k.F()}")
        }
        """,
        """
        root W root F
        j F
        c W c F

        """);

    /// <summary>
    /// 'Third' overrides the abstract method of 'Second', but not the getter of 'First', which has the same .NET name.
    /// </summary>
    [Fact]
    public Task PropertyAndMethodLikeItsGetter_AreBothLeftOut() => AssertRunsWithLibraryAsync(
        """
        public interface P { let W: Any }
        public interface M { func get_W(): Any }
        public interface N { func get_W(): String }
        public abstract class First : P
        public abstract class Second : First(), M
        public abstract class Third : Second(), N
        """,
        """
        class C : Third(), P, M, N { override let P.W: Any = "p"; override func M.get_W(): Any = "m"; override func N.get_W(): String = "n" }
        class D : Third(), P { override let P.W: Any = "p"; override func get_W(): String = "d" }
        func Show(p: P, m: M, n: N) { Print("${p.W} ${m.get_W()} ${n.get_W()}") }
        func Main() { Show(C(), C(), C()); Show(D(), D(), D()) }
        """,
        """
        p m n
        p d d

        """);

    /// <summary>
    /// A class has no abstract member where .NET would run it for a default that no bridge can call: one of an interface that is
    /// not visible in the assembly, or a body in C#.
    /// </summary>
    [Fact]
    public async Task DefaultNamedLikeTheMember_RunsWhereNoBridgeCanCallIt()
    {
        using var first = new SilkLibrary(
            "First",
            """
            internal interface Hidden { func get_Rank(): Int = 9 }
            public abstract class Root : Hidden { func Get() = (self as Hidden).get_Rank() }
            func Main() { }
            """,
            TestReferences.WithLibrary);
        using var second = new SilkLibrary(
            "Second",
            """
            public interface Ranked { let Rank: Int }
            public abstract class BelowHidden : Root(), Ranked
            public abstract class WithCSharpBody : ISettlesRank, Ranked
            func Main() { }
            """,
            first.Options);
        await AssertRunsAsync(
            """
            class A : BelowHidden(), Ranked { override let Ranked.Rank: Int = 1 }
            class B : WithCSharpBody(), Ranked { override let Ranked.Rank: Int = 2 }
            func Main() { Print("${A().Get()} ${(A() as Ranked).Rank} ${Ranks.GetNeeded(B())} ${(B() as Ranked).Rank}") }
            """,
            "9 1 9 2\n",
            second.Options);
    }

    /// <summary>
    /// The library implements the member that its first class leaves out. A default that the program adds is still not for that.
    /// </summary>
    [Fact]
    public Task DefaultLikeAMemberThatTheLibraryImplements_RunsBesideIt() => AssertRunsWithLibraryAsync(
        """
        public interface K { func F(): Any }
        public abstract class A : K
        public abstract class B : A(), K { override func K.F(): Any = "b" }

        public interface N { func F(): Any = "N" }
        public interface N2 : N { override func F(): Any }
        public abstract class C : N2
        public abstract class D : C(), N { override func N.F(): Any = "d" }

        public interface M { func F(): Any = "M" }
        """,
        """
        interface M2 : M { override func M.F(): Any = "M2" }
        class E : B(), M2, K
        class G : D(), M
        func Main() { Print("${(E() as M).F()} ${(E() as K).F()}"); Print("${(G() as M).F()} ${(G() as N).F()}") }
        """,
        """
        M2 b
        M d

        """);

    /// <summary>
    /// 'B' gets a new default for 'M' and an abstract member with a more specific type at once. It has one bridge for 'M'.
    /// </summary>
    [Fact]
    public Task NewDefaultBesideANewMember_HasOneBridge() => AssertRunsWithLibraryAsync(
        """
        public interface K { func F(): Any }
        public interface M { func F(): String }
        public interface M1 : M { override func M.F(): String = "M1" }
        public abstract class A : K, M1 { func G() = "${(self as K).F()} ${(self as M).F()}" }
        """,
        """
        public interface K2 { func F(): String }
        public interface M2 : M1 { override func M.F(): String = "M2" }
        public abstract class B : A(), K2, M2
        class C : B(), K, K2 { override func K.F(): Any = "k"; override func K2.F(): String = "k2" }
        func Main() { Print("${C().G()} ${(C() as K2).F()}") }
        """,
        """
        k M2 k2

        """);

    /// <summary>
    /// Each class is in another assembly. The method and the property have the same .NET name, but not the same type.
    /// </summary>
    [Fact]
    public async Task MethodImplementedInAnotherLibrary_LeavesTheProperty()
    {
        using var first = new SilkLibrary(
            "First",
            """
            public interface M { func get_W(): Any }
            internal interface P { let W: String }
            public abstract class A : M, P { func G() = "${(self as M).get_W()} ${(self as P).W}" }
            func Main() { }
            """);
        using var second = new SilkLibrary(
            "Second",
            """
            public abstract class Public : A() { override func get_W(): Any = "public" }
            public abstract class Explicit : A(), M { override func M.get_W(): Any = "explicit" }
            func Main() { }
            """,
            first.Options);
        await AssertRunsAsync(
            """
            class C : Public() { override let W: String = "c" }
            class D : Explicit() { override let W: String = "d" }
            func Main() { Print(C().G()); Print(D().G()) }
            """,
            "public c\nexplicit d\n",
            second.Options);
    }

    /// <summary>
    /// 'A' would replace the explicit implementation in another assembly with an abstract member, and no bridge can call that.
    /// </summary>
    [Fact]
    public async Task ExplicitImplementationInAnotherLibrary_RunsBesideTheMember()
    {
        using var first = new SilkLibrary(
            "First", "public interface I { let W: Any }; public open class Root : I { override let I.W: Any = \"root\" }; func Main() { }");
        using var second = new SilkLibrary(
            "Second", "public interface K { func get_W(): Any }; public abstract class A : Root(), I, K; func Main() { }", first.Options);
        await AssertRunsAsync(
            """
            class C : A(), K { override func K.get_W(): Any = "c" }
            func Main() { Print("${(C() as I).W} ${(C() as K).get_W()}") }
            """,
            "root c\n",
            second.Options);
    }

    /// <summary>
    /// A class in C# has no bridge to the default, so a subclass that lists the interface needs one itself.
    /// </summary>
    [Fact]
    public async Task ClassOfAnotherLanguageBetween_HasNoBridgeToTheDefault()
    {
        const string Interfaces = "public interface M { func get_W(): Any }; public interface P { var W: Any get() = \"P\" }; func Main() { }\n";
        using var first = new SilkLibrary("First", $"{Interfaces}public abstract class A : M");
        // The compiler would add the bridge, so it does not see the abstract member here.
        using var withoutMember = new SilkLibrary("First", $"{Interfaces}public abstract class A");
        using var second = SilkLibrary.OfAnotherLanguage("Second", "public abstract class B : A(), P; func Main() { }", withoutMember.Options);
        await AssertRunsAsync(
            """
            class C : B(), M, P { override func M.get_W(): Any = "c" }
            func Main() { Print("${(C() as P).W} ${(C() as M).get_W()}") }
            """,
            "P c\n",
            first.Options with { ReferencePaths = [.. first.Options.ReferencePaths, second.Options.ReferencePaths[^1]] });
    }

    /// <summary>
    /// A class in C# has the default, and the library class lists its interface again. A subclass then has the member, too.
    /// </summary>
    [Fact]
    public async Task InterfaceListedAgainOverACSharpClass_KeepsItsDefault()
    {
        using var library = new SilkLibrary(
            "Lib",
            "public interface Ranked { let Rank: Int }; public abstract class A : AbstractDefaultRank(), IGetsRank, Ranked; func Main() { }",
            TestReferences.WithLibrary);
        await AssertRunsAsync(
            """
            class C : A(), Ranked { override let Ranked.Rank: Int = 3 }
            func Main() { Print("${C().get_Rank()} ${Ranks.Get(C())} ${(C() as Ranked).Rank}") }
            """,
            "9 9 3\n",
            library.Options);
    }

    /// <summary>
    /// The library has a bridge to its own default. A subclass, or an abstract class above it, gets another one from an interface.
    /// </summary>
    [Fact]
    public Task DefaultThatReplacesABridgedOne_Runs() => AssertRunsWithLibraryAsync(
        """
        public interface VA { var W: Any get() = "VA" }
        public interface G { func get_W(): Any }
        public abstract class A : VA, G
        """,
        """
        interface VM : VA { override var W: Any get() = "VM" }
        class C : A(), VM, G { override func G.get_W(): Any = "C" }
        abstract class M : A(), VM
        class D : M(), G { override func G.get_W(): Any = "D" }
        func Main() { Print("${(C() as VA).W} ${(C() as G).get_W()} ${(D() as VA).W} ${(D() as G).get_W()}") }
        """,
        "VM C VM D\n");

    /// <summary>
    /// The library gets the default of a member that it left out from an interface that the program cannot use.
    /// </summary>
    [Theory]
    [InlineData("internal interface I { func F(): Any }", "override func F(): Any", "abstract")]
    [InlineData("internal interface I { func F(): Any }", "override func I.F(): Any", "open")]
    [InlineData("public interface I { func F(): Any }", "override func I.F(): Any", "abstract")]
    public Task HiddenDefaultOfALeftOutMember_RunsInASubclass(string declaration, string member, string modifier) => AssertRunsWithLibraryAsync(
        $$"""
        {{declaration}}
        internal interface O : I { {{member}} = "O" }
        public abstract class A : I { func Show() { Print((self as I).F()) } }
        public {{modifier}} class B : A(), O
        """,
        "class C : B(); func Main() { C().Show() }",
        "O\n");

    /// <summary>
    /// A class leaves out a member of the other kind below one that leaves out a hidden member. .NET would take a public override
    /// for the closest of the two.
    /// </summary>
    [Theory]
    [InlineData("internal interface I { func get_W(): Any }", "get_W()", "P", "override let P.W: Any = 1; override func get_W(): Any = 2", "W")]
    [InlineData("internal interface I { let W: Any }", "W", "M", "override func M.get_W(): Any = 1; override let W: Any = 2", "get_W()")]
    public async Task HiddenMemberAboveOneOfTheOtherKind_IsOverridden(string hidden, string hiddenUse, string other, string members, string otherUse)
    {
        var above = $$"""
            public interface P { let W: Any }; public interface M { func get_W(): Any }; {{hidden}}
            public abstract class A : I { func Show() { Print((self as I).{{hiddenUse}}) } }
            """;
        var between = $"public abstract class B : A(), {other}";
        var program = $"class C : B(), {other} {{ {members} }}; func Main() {{ C().Show(); Print((C() as {other}).{otherUse}) }}";
        using var whole = new SilkLibrary("Lib", $"{above}\n{between}\nfunc Main() {{ }}");
        using var first = new SilkLibrary("Lib", $"{above}\nfunc Main() {{ }}");

        await AssertRunsAsync(program, "2\n1\n", whole.Options);
        await AssertRunsAsync($"{between}\n{program}", "2\n1\n", first.Options);
    }

    /// <summary>
    /// The class that leaves out a member has a <c>protected</c> one of the other kind from its base class.
    /// </summary>
    [Theory]
    [InlineData("func get_W(): Int", "func G.get_W(): Int", "let W: Int", "get_W()", "W")]
    [InlineData("let W: Int", "let G.W: Int", "func get_W(): Int", "W", "get_W()")]
    public Task ProtectedMemberAboveOneOfTheOtherKind_IsOverridden(string leftOut, string implementation, string own, string leftOutUse, string ownUse) => AssertRunsWithLibraryAsync(
        $$"""
        public interface G { {{leftOut}} }
        public open class A {
            protected open {{own}} = 1
            func Show() { Print({{ownUse}}) }
        }
        public abstract class B : A(), G
        """,
        $$"""
        class C : B(), G {
            override protected {{own}} = 2
            override {{implementation}} = 3
        }
        func Main() { C().Show(); Print((C() as G).{{leftOutUse}}) }
        """,
        "2\n3\n");

    /// <summary>
    /// No program can name the type of the C# default. .NET tells the two methods apart, so no bridge is needed.
    /// </summary>
    [Fact]
    public async Task DefaultWithATypeThatSilkCannotName_NeedsNoBridge()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            public interface Counted { func get_Rank(): Int }
            public abstract class A : Counted
            public abstract class B : A(), IMayRank, Counted { override func Counted.get_Rank(): Int = 2 }
            func Main() { }
            """,
            TestReferences.WithLibrary);
        await AssertRunsAsync(
            """
            class C : B(), Counted { override func Counted.get_Rank(): Int = 3 }
            func Main() { Print("${(C() as Counted).get_Rank()} ${Ranks.GetOrZero(C())}") }
            """,
            "3 9\n",
            library.Options);
    }

    /// <summary>
    /// The library has a bridge to the default of the C# interface because of the member that it leaves out. The accessor of the
    /// subclass is an error all the same, as in one program.
    /// </summary>
    [Fact]
    public void AccessorBelowABridgedCSharpDefault_IsReportedAsInOneProgram()
    {
        const string Library = "public interface Ranked { let Rank: Int }; public abstract class A : AbstractDefaultRank(), Ranked";
        const string Program = "class C : A() { override let Rank: Int = 3 }; func Main() { }";
        const string Expected = "The getter of 'C.Rank' cannot implement the method 'IGetsRank.get_Rank'; list 'IGetsRank' and implement it explicitly, as 'override func IGetsRank.get_Rank'";
        using var library = new SilkLibrary("Lib", $"{Library}; func Main() {{ }}", TestReferences.WithLibrary);

        AssertDiagnostics(library.Options, Program, $"SILK2330 1:30: {Expected}");
        AssertDiagnostics(TestReferences.WithLibrary, $"{Library}\n{Program}", $"SILK2330 2:30: {Expected}");
    }

    /// <summary>
    /// The library has the bridge to its hidden default already, so nothing is reported.
    /// </summary>
    [Fact]
    public Task HiddenDefaultInTheLibrary_RunsBesideTheMember() => AssertRunsWithLibraryAsync(
        """
        public interface P { let W: Any }
        internal interface Hidden { func get_W(): Any = "hidden" }
        public abstract class A : P
        public abstract class B : A(), Hidden { func G() = "${(self as Hidden).get_W()} ${(self as P).W}" }
        """,
        """
        class C : B(), P { override let P.W: Any = "c" }
        func Main() { Print(C().G()) }
        """,
        """
        hidden c

        """);

    /// <summary>
    /// The body of a .NET interface that may give null runs for that interface only.
    /// </summary>
    [Fact]
    public async Task DefaultThatMayBeNull_StaysBesideTheMemberOfALibrary()
    {
        using var library = new SilkLibrary(
            "Lib", "public interface Tagged { func GetTag(): Any }; public abstract class Tag : Tagged; func Main() { }", TestReferences.WithLibrary);
        await AssertRunsAsync(
            """
            class P : Tag(), IMayTag, Tagged { override func Tagged.GetTag(): Any = 1 }
            func Main() { Print("${(P() as IMayTag).GetTag()} ${(P() as Tagged).GetTag()}") }
            """,
            "null 1\n",
            library.Options);
    }

    /// <summary>
    /// The abstract member is in another assembly, so it is too late to leave it out for a body that no bridge can call.
    /// </summary>
    [Fact]
    public void DefaultNamedLikeTheMemberOfALibrary_IsReportedWhereNoBridgeCanCallIt()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            public interface Ranked { let Rank: Int; func get_Item(index: Int): Int }
            public abstract class A : Ranked { override func get_Item(index: Int): Int = 0 }
            public abstract class B : Ranked { override let Rank: Int = 0 }
            public interface Leveled { func get_Level(): Int; func set_Level(value: Int) }
            public abstract class Level : Leveled
            public interface Counted { func get_Rank(): Int }
            public abstract class Count : Counted
            public abstract class One : Count(), Counted { override func Counted.get_Rank(): Int = 1 }
            public abstract class Two : AbstractDefaultRank(), Counted
            func Main() { }
            """,
            TestReferences.WithLibrary);
        AssertDiagnostics(
            library.Options,
            """
            open class C : A(), ISettlesRank, Ranked { override let Ranked.Rank: Int = 1 }
            class D : C(), ISettlesRank
            class E : A(), ISettlesRank, Ranked { override let Ranked.Rank: Int = 1; override func INeedsRank.get_Rank(): Int = 2 }
            class F : A(), IHiddenRank, Ranked { override let Ranked.Rank: Int = 1 }
            class G : B(), IRankExtras, Ranked { override func Ranked.get_Item(index: Int): Int = 1 }
            class H : A(), ISettlesRank, IHiddenRank { override let Rank: Int = 1 }
            class I : A(), ISettlesRank, ISettlesRankToo { override let Rank: Int = 1 }
            class J : Level(), ISettlesLevel, Leveled { override func Leveled.get_Level(): Int = 1; override func Leveled.set_Level(value: Int) { } }
            open class K : One(), ISettlesRank
            class L : K(), ISettlesRank
            class M : Count(), ISettlesRank, Counted { override func Counted.get_Rank(): Int = 1 }
            class N : Count(), ISettlesRank, IHiddenRank { override func get_Rank(): Int = 1 }
            class O : Count(), ISettlesRank, ISettlesRankToo, Counted { override func Counted.get_Rank(): Int = 1 }
            class Q : Two(), IGetsRankAgain, Counted { override func Counted.get_Rank(): Int = 1 }
            func Main() { }
            """,
            "SILK2330 1:21: The getter of 'A.Rank' cannot implement the method 'INeedsRank.get_Rank'; implement it explicitly, as 'override func INeedsRank.get_Rank'",
            "SILK2226 4:16: 'F' cannot implement 'IHiddenRank.get_Rank' because it is not accessible",
            "SILK2226 5:16: 'G' cannot implement 'IRankExtras.subscript' because Silk cannot declare indexers yet",
            "SILK2330 6:57: The getter of 'H.Rank' cannot implement the method 'INeedsRank.get_Rank'; implement it explicitly, as 'override func INeedsRank.get_Rank'",
            "SILK2330 6:57: The getter of 'H.Rank' cannot implement the method 'IHiddenRank.get_Rank'; give the property another name",
            "SILK2267 7:30: 'I' inherits 'get_Rank' from both 'ISettlesRank' and 'ISettlesRankToo'; override it to choose one",
            "SILK2330 8:20: The method 'Level.get_Level' cannot implement the getter of 'INeedsLevel.Level'; implement the property explicitly, as 'override var INeedsLevel.Level'",
            "SILK2198 9:12: 'K' does not implement 'INeedsRank.get_Rank(): Int'",
            "SILK2198 11:7: 'M' does not implement 'INeedsRank.get_Rank(): Int'",
            "SILK2267 13:34: 'O' inherits 'get_Rank' from both 'ISettlesRank' and 'ISettlesRankToo'; override it to choose one",
            "SILK2198 14:7: 'Q' does not implement 'IGetsRank.get_Rank(): Int'");
    }

    /// <summary>
    /// The same where a class of the library overrides the member with one of a more specific type.
    /// </summary>
    [Fact]
    public async Task DefaultNamedLikeAMemberWithAMoreSpecificTypeBelow_IsReportedWhereNoBridgeCanCallIt()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            public interface Labelled { let Label: Any }
            public abstract class A : Labelled
            public abstract class B : A() { override let Label: String = "B" }
            public interface Captioned { func get_Caption(): Any }
            public abstract class M : Captioned
            public abstract class N : M() { override func get_Caption(): String = "N" }
            func Main() { }
            """,
            TestReferences.WithLibrary);
        AssertDiagnostics(
            library.Options,
            """
            class C : B(), ISettlesLabel
            class D : B(), ISettlesLabel { override let Label: String = "D" }
            class E : D2(), ISettlesLabel
            open class D2 : B() { override let Label: String = "D2" }
            class F : A(), ISettlesLabel, Labelled { override let Labelled.Label: Any = "F" }
            class G : N(), ISettlesCaption
            class H : N(), ISettlesCaption { override func get_Caption(): String = "H" }
            func Main() { }
            """,
            "SILK2330 1:16: The getter of 'B.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 2:45: The getter of 'D.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 3:17: The getter of 'D2.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 5:16: The getter of 'A.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 6:16: The method 'N.get_Caption' cannot implement the getter of 'IHasCaption.Caption'; implement the property explicitly, as 'override let IHasCaption.Caption'",
            "SILK2330 7:48: The method 'H.get_Caption' cannot implement the getter of 'IHasCaption.Caption'; implement the property explicitly, as 'override let IHasCaption.Caption'");
        await AssertRunsAsync(
            """
            class C : B(), ISettlesLabel { override func INeedsLabel.get_Label(): Any = "C" }
            func Main() { Print("${(C() as Labelled).Label} ${(C() as INeedsLabel).get_Label()}") }
            """,
            "B C\n",
            library.Options);
    }

    /// <summary>
    /// An abstract class of a second library gets the body from a C# interface. It need not implement the member, but its subclasses
    /// must.
    /// </summary>
    [Fact]
    public void DefaultNamedLikeTheMemberOfALibrary_IsReportedBelowAnAbstractClassOfAnother()
    {
        using var first = new SilkLibrary(
            "First",
            "public interface Counted { func get_Rank(): Int }; public abstract class Count : Counted; func Main() { }",
            TestReferences.WithLibrary);
        using var second = new SilkLibrary("Second", "public abstract class Settled : Count(), ISettlesRank; func Main() { }", first.Options);
        AssertDiagnostics(
            second.Options,
            "class C : Settled(), Counted { override func Counted.get_Rank(): Int = 1 }; func Main() { }",
            "SILK2198 1:7: 'C' does not implement 'INeedsRank.get_Rank(): Int'");
    }

    [Fact]
    public Task TypesOfTwoInterfaces_MayOnlyFitTogetherInTheSubclass() => AssertRunsWithLibraryAsync(
        """
        public interface X { let N: Int }
        public interface Y { let M: Int }
        public interface I { func F(): X; let P: X }
        public interface K { func F(): Y; let P: Y }
        public abstract class Both : I, K
        public abstract class First : I
        public abstract class Second : First(), K
        """,
        """
        class XY : X, Y { override let N: Int = 1; override let M: Int = 2 }
        class C : Both() { override func F(): XY = XY(); override let P: XY = XY() }
        class D : Second() { override func F(): XY = XY(); override let P: XY = XY() }
        func Show(i: I, k: K) { Print("${i.F().N} ${k.F().M} ${i.P.N} ${k.P.M}") }
        func Main() { Show(C(), C()); Show(D(), D()) }
        """,
        """
        1 2 1 2
        1 2 1 2

        """);

    [Fact]
    public Task InterfaceThatIsNotPublicBesideAPublicOne_IsImplementedToo() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Int = 1 }
        internal interface Hidden : A { override func F(): Int }
        public interface K : A { override func F(): Int }
        internal interface Own { func P(): Any }
        public interface Shown { func P(): Any }
        public abstract class Base : Hidden, K, Own, Shown { func G() = "${(self as Hidden).F()} ${(self as Own).P()} ${(self as Shown).P()}" }
        """,
        """
        class C : Base() { override func F() = 7; override func P(): String = "c" }
        class D : Base(), K { override func K.F() = 8; override func P(): Any = "d" }
        func Use(b: Base) { Print("${b.G()} ${b.P()}") }
        func Main() { Use(C()); Use(D()) }
        """,
        """
        7 c c c
        8 d d d

        """);

    /// <summary>
    /// A member of an interface that the program cannot use is one of the library's class. <c>super</c> runs the override of the
    /// closest base class in the program all the same.
    /// </summary>
    [Fact]
    public Task MethodOfAHiddenInterface_OnSuper_RunsTheClosestOverride() => AssertRunsWithLibraryAsync(
        """
        internal interface N { func F(): String; func G(x: Int): Any }
        public abstract class A : N { func T() = "${(self as N).F()} ${(self as N).G(1)}" }
        """,
        """
        abstract class M : A() { override func F(): String = "MF"; override func G(x: Int): String = "MG$x" }
        class C : M() { override func F(): String = "c" + super.F(); override func G(x: Int) = "c${super.G(x).Length}" + super<M>.G(x) }
        abstract class Between : M() { override func F(): String = "b" + super.F() }
        abstract class Nothing : Between()
        class D : Nothing() { override func F() = "d" + super.F(); func Other() = super.F() + super.G(2) }
        func Main() { Print(C().T()); Print(D().T()); Print(D().Other()) }
        """,
        """
        cMF c3MG1
        dbMF MG1
        bMFMG2

        """);

    [Fact]
    public Task PropertyOfAHiddenInterface_OnSuper_RunsTheClosestOverride() => AssertRunsWithLibraryAsync(
        """
        internal interface N { let P: String; var Q: Int }
        public abstract class A : N { func T() { let n = self as N; n.Q += 1; Print("${n.P} ${n.Q}") } }
        """,
        """
        abstract class M : A() { override let P: String = "MP"; override var Q: Int = 3 set(value) { field = value * 2 } }
        class C : M() { override var P: String get() = "c" + super.P; override var Q: Int get() = super.Q + 100 set(value) { super.Q = value } }
        abstract class Nothing : M()
        class D : Nothing() { override var P: String get() = "d" + super.P; override var Q: Int get() = super<Nothing>.Q set(value) { super<Nothing>.Q += value } }
        func Main() { C().T(); D().T() }
        """,
        """
        cMP 308
        dMP 14

        """);

    /// <summary>
    /// A call names the override, whose parameter names and more specific type it uses, with the default values of the interface.
    /// </summary>
    [Fact]
    public Task OverrideForAHiddenInterface_IsNamedByCalls() => AssertRunsWithLibraryAsync(
        """
        internal interface N { func F(x: Int = 5, y: Int = 6): Any }
        public abstract class A : N { func T() = "${(self as N).F()}" }
        """,
        """
        open class M : A() { override func F(z: Int, y: Int): String = "M$z$y" }
        class C : M() { override func F(z: Int, y: Int): String = "c" + super.F(z) + super.F(y: 1); func Own() = F(z: 2).Length }
        func Main() { Print(C().T()); Print(C().Own()); Print(M().F(z: 3)); Print(M().F().Length) }
        """,
        """
        cM56M51
        7
        M36
        3

        """);

    /// <summary>
    /// The override counts as declared by its own class, so a call takes it before an overload of the library's class
    /// that fits too.
    /// </summary>
    [Theory]
    [InlineData("func F(x: Any)")]
    [InlineData("protected func F(x: Any)")]
    [InlineData("func F(x: Any, y: Int = 2)")]
    public Task OverrideForAHiddenInterface_ComesBeforeOverloadsOfTheLibrary(string overload) => AssertRunsWithLibraryAsync(
        $$"""
        internal interface N { func F(x: Int): String }
        public abstract class A : N { func T() = (self as N).F(1); {{overload}} = "A" }
        """,
        """
        abstract class M : A() { override func F(x: Int): String = "M"; open func F(x: Double) = "D"; func Own() = F(1) + self.F(1) + F(1.5) + F("") }
        class C : M() { override func F(x: Int): String = "c" + super.F(x) + super.F(1.5) + super.F("") }
        class D : M() { func Inherited() = F(1) + F(1.5) + F("") }
        func Main() { Print("${C().T()} ${C().F(1)} ${C().Own()} ${D().F(1)} ${D().Own()} ${D().Inherited()}") }
        """,
        "cMDA cMDA cMDAcMDADA M MMDA MDA\n");

    /// <summary>
    /// The program's own interface can have the same method, also with a more specific type than the library's class has.
    /// </summary>
    [Theory]
    [InlineData("Any")]
    [InlineData("Any = 3")]
    [InlineData("String")]
    [InlineData("String = \"I\"")]
    public Task OverrideForAHiddenInterfaceAndAListedOne_IsCalled(string typeAndBody) => AssertRunsWithLibraryAsync(
        """
        internal interface N { func F(): Any }
        public abstract class A : N { func T() = "${(self as N).F()}" }
        """,
        $$"""
        interface I { func F(): {{typeAndBody}} }
        abstract class M : A() { override func F(): String = "M" }
        class C : M(), I { override func F(): String = "C" + super.F() }
        abstract class Lists : A(), I { override func F(): String = "L" }
        class D : Lists() { override func F(): String = "D" + super.F() }
        class E : Lists()
        func Main() { Print("${C().T()} ${(C() as I).F()} ${D().T()} ${D().F()} ${E().F()}") }
        """,
        "CM CM DL DL L\n");

    [Fact]
    public Task PropertyForAHiddenInterfaceAndAListedOne_IsOverridden() => AssertRunsWithLibraryAsync(
        """
        internal interface N { let P: Any }
        public abstract class A : N { func T() = "${(self as N).P}" }
        """,
        """
        interface I { let P: String }
        class C : A(), I { override let P: String = "C" }
        abstract class Lists : A(), I { override let P: String = "L" }
        class D : Lists() { override var P: String get() = "D" + super.P }
        class E : Lists()
        func Main() { Print("${C().T()} ${C().P.Length} ${(C() as I).P} ${D().T()} ${(D() as I).P} ${E().T()} ${E().P}") }
        """,
        "C 1 C DL DL L L\n");

    [Theory]
    [InlineData(
        "abstract class M : A(); class C : M() { override func F() = super.F(); override let P = super.P }",
        "SILK2234 1:67: Cannot call 'A.F' with 'super' because it is abstract",
        "SILK2234 1:95: Cannot call 'A.P' with 'super' because it is abstract")]
    [InlineData(
        "abstract class M : A() { abstract override func F(): Int; override let P = 1 }; class C : M() { override func F() = super.F() }",
        "SILK2234 1:123: Cannot call 'M.F' with 'super' because it is abstract")]
    public void AbstractMemberOfAHiddenInterface_OnSuper_IsReported(string program, params string[] expected)
    {
        using var library = new SilkLibrary("Lib", "internal interface N { func F(): Int; let P: Int }; public abstract class A : N; func Main() { }");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", expected);
    }

    [Fact]
    public async Task ClassesOfTwoLibraries_LeaveOutMembers()
    {
        const string First = """
            public interface I { func F(): Any; func H(): Int }
            public abstract class A : I { func G() = "${(self as I).F()} ${(self as I).H()}" }
            """;
        const string Second = """
            public interface J : I { override func F(): String }
            public abstract class B : A(), J { override func H() = 1 }
            """;
        const string Program = """
            class C : B() { override func F(): String = "c" }
            class D : B() { override func F() = "x"; override func H() = 7 }
            func Main() { Print(C().G()); Print(D().G()) }
            """;
        const string Expected = "c 1\nx 7\n";
        await AssertRunsAsync($"{First}\n{Second}\n{Program}", Expected);
        using var first = new SilkLibrary("First", $"{First}\nfunc Main() {{ }}");
        using var second = new SilkLibrary("Second", $"{Second}\nfunc Main() {{ }}", first.Options);
        await AssertRunsAsync(Program, Expected, second.Options);
    }

    private const string Leaves = """
        public interface I { func F(): Int; let P: Int }
        internal interface Secret { func S(): Int }
        public abstract class A : I
        public abstract class B : A(), Secret { override func F(): Int = 1 }
        """;

    /// <summary>
    /// The errors are those of one program. A member of an interface that the program cannot use is one of the class.
    /// </summary>
    [Theory]
    [InlineData("class C : A()", "SILK2198 1:7: 'C' does not implement 'I.F(): Int' and 'I.P: Int'")]
    [InlineData("class C : B()", "SILK2198 1:7: 'C' does not implement 'B.S(): Int' and 'I.P: Int'")]
    [InlineData("class C : A(), I", "SILK2198 1:7: 'C' does not implement 'I.F(): Int' and 'I.P: Int'")]
    [InlineData("class C : A() { override let P = 2 }", "SILK2198 1:7: 'C' does not implement 'I.F(): Int'")]
    [InlineData("class C : A() { func F() = 1; override let P = 2 }", "SILK2122 1:22: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("class C : A() { override func F() = \"\"; override let P = 2 }",
        "SILK2126 1:31: 'F' returns 'String', but 'I.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("class C : A() { override func F(x: Int) = 1; override let P = 2 }", "SILK2125 1:31: 'F(Int)' overrides nothing; 'I' declares 'F()'")]
    [InlineData("class C : A() { override func F() = super.F(); override let P = 2 }", "SILK2234 1:43: Cannot call 'I.F' with 'super' because it is abstract")]
    [InlineData("open class C : A() { final override func F() = 1; override let P = 2 }; class D : C() { override func F() = 2 }",
        "SILK2196 1:103: Cannot override 'C.F' because it is marked 'final'")]
    public void WrongOverride_IsReported(string program, string expected)
    {
        using var library = new SilkLibrary("Lib", $"{Leaves}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// A class replaces an explicit implementation of the library only with another one, as in one program.
    /// </summary>
    [Theory]
    [InlineData("class C : A() { override func G() = 1; override func F() = 2 }", "SILK2319 1:54: 'F' overrides nothing; 'A' implements 'I.F' explicitly")]
    [InlineData("abstract class C : A() { override let P = 2 }", "SILK2319 1:39: 'P' overrides nothing; 'A' implements 'I.P' explicitly")]
    public void OverrideOfAnExplicitImplementation_IsReported(string program, string expected)
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            public interface I { func F(): Int; func G(): Int; let P: Int }
            public abstract class A : I { override func I.F() = 1; override let I.P = 1 }
            func Main() { }
            """);
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", expected);
    }

    private const string KeptMembers = """
        public interface X
        public interface Y
        public class XY : X, Y
        public interface I { func F(): Int; func H(): X }
        public interface K { func H(): Y }
        public abstract class A : I, K { override func I.F() = 1 }
        public interface J { let P: Int; let Q: X }
        public interface L { let Q: Y }
        public abstract class B : J, L { override let J.P = 1 }
        """;

    /// <summary>
    /// A member like one that the library implements explicitly is unrelated to it, also if the class implements
    /// another member of the interface.
    /// </summary>
    [Fact]
    public Task MemberLikeAKeptOne_IsUnrelated()
        => AssertRunsWithLibraryAsync(
            KeptMembers,
            """
            open class C : A() { open func F() = 7; override func H() = XY() }
            abstract class M : A() { open func F() = 8; override func H() = XY() }
            class D : M()
            open class E : B() { open let P = 9; override let Q = XY() }
            func Main() {
                Print("${C().F()} ${(C() as I).F()} ${(C() as K).H() is XY} ${D().F()} ${(D() as I).F()}")
                Print("${E().P} ${(E() as J).P} ${(E() as L).Q is XY}")
            }
            """,
            "7 1 true 8 1\n9 1 true\n");

    /// <summary>
    /// 'A' has no abstract member for <c>H</c>, because no type of its interfaces fits both. Below a class in another language, a
    /// class then implements it only as one that has the interface in .NET, which would also match <c>F</c> again.
    /// </summary>
    [Theory]
    [InlineData("open class C : OfA() { open func F() = 7; override func H() = XY() }", "SILK2226 1:12: 'C' cannot implement 'I.H' because .NET would then run 'C.F' for 'I.F'")]
    [InlineData(
        "abstract class M : OfA() { open func F() = 7; override func H() = XY() }; class C : M()",
        "SILK2226 1:81: 'C' cannot implement 'I.H' because .NET would then run 'M.F' for 'I.F'")]
    [InlineData(
        "open class C : OfB() { open let P = 7; override let Q = XY() }",
        "SILK2226 1:12: 'C' cannot implement 'J.Q' because .NET would then run 'C.P' for 'J.P'")]
    [InlineData("open class C : A() { open func F() = 7 }", "SILK2198 1:12: 'C' does not implement 'I.H(): X' and 'K.H(): Y'")]
    [InlineData(
        "interface D : K { override func H(): Y = XY() }\nopen class C : OfA(), D { open func F() = 7 }",
        "SILK2267 2:23: 'C' inherits 'H' from both 'I' and 'D'; override it to choose one")]
    public void MethodThatNetWouldRunForAKeptMember_IsReported(string program, string expected)
    {
        using var library = new SilkLibrary("Lib", $"{KeptMembers}\nfunc Main() {{ }}");
        using var second = SilkLibrary.OfAnotherLanguage(
            "Second", "public abstract class OfA : A(); public abstract class OfB : B(); func Main() { }", library.Options);
        AssertDiagnostics(second.Options, $"{program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// The class has no member of its own for one of a hidden interface if a subclass could not name a type in the signature, or
    /// if no one type fits all interfaces. No class of another assembly can then implement it.
    /// </summary>
    [Fact]
    public void MemberThatNoProgramCanImplement_IsReportedAtTheClass()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            internal class Secret
            internal interface Hidden { func F(): Secret; func G(): Int }
            public abstract class A : Hidden
            public interface X
            public interface Y
            internal interface I { func F(): X }
            internal interface K { func F(): Y }
            public abstract class Both : I, K
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            """
            class C : A() { override func G(): Int = 1 }
            class D : Both()
            class XY : X, Y
            class E : Both() { override func F(): XY = XY() }
            func Main() { }
            """,
            "SILK2198 1:7: 'C' does not implement 'Hidden.F(): Secret'",
            "SILK2198 2:7: 'D' does not implement 'I.F(): X' and 'K.F(): Y'",
            "SILK2124 4:34: 'F' overrides nothing; no base type of 'E' has a member named 'F'");
    }

    /// <summary>
    /// A class in another language extends the abstract one and need not list its interfaces, which its subclasses have all the
    /// same. It overrides the member that the compiler added to the abstract class.
    /// </summary>
    [Fact]
    public async Task ClassOfAnotherLanguageBetween_LeavesOutTheMembersToo()
    {
        using var first = new SilkLibrary(
            "First",
            """
            public interface I { func F(): Any; let P: Any }
            public interface J : I { override func F(): Any = "J"; override var P: Any get() = "JP" }
            internal interface Hidden { func H(): Any }
            public abstract class A : I { func G() = "${(self as I).F()} ${(self as I).P}" }
            public abstract class B : Hidden { func G() = "${(self as Hidden).H()}" }
            func Main() { }
            """);
        using var second = SilkLibrary.OfAnotherLanguage(
            "Second",
            """
            public abstract class Plain : A()
            public abstract class Overriding : B() { override func H(): String = "o" }
            func Main() { }
            """,
            first.Options);
        await AssertRunsAsync(
            """
            class C : Plain() { override func F(): Any = "c"; override let P: String = "p" }
            class D : Plain(), J
            class E : Plain(), I { override func I.F(): Any = "e"; override let I.P: Any = "ep" }
            class H : Overriding()
            class K : Overriding() { override func H(): String = super.H() + "k" }
            func Main() { Print(C().G()); Print(D().G()); Print(E().G()); Print(H().G()); Print(K().G()) }
            """,
            "c p\nJ JP\ne ep\no\nok\n",
            second.Options);
        AssertDiagnostics(
            second.Options, "class C : Plain(); func Main() { }", "SILK2198 1:7: 'C' does not implement 'I.F(): Any' and 'I.P: Any'");
    }

    /// <summary>
    /// A class in C# can implement the interface member explicitly and still leave the abstract member of the class that it
    /// extends. A subclass must then override that.
    /// </summary>
    [Fact]
    public async Task ExplicitImplementationInAnotherLanguage_LeavesTheAbstractMember()
    {
        const string Interface = "public interface I { func F(): Any }\nfunc Main() { }\n";
        using var first = new SilkLibrary("First", $$"""{{Interface}}public abstract class A : I { func G() = (self as I).F() }""");
        // The compiler would override the abstract member too, so it does not see one here.
        using var withoutMember = new SilkLibrary("First", $"{Interface}public abstract class A");
        using var second = SilkLibrary.OfAnotherLanguage(
            "Second", "public abstract class M : A(), I { override func I.F(): Any = \"M\" }; func Main() { }", withoutMember.Options);
        var options = first.Options with { ReferencePaths = [.. first.Options.ReferencePaths, second.Options.ReferencePaths[^1]] };

        await AssertRunsAsync(
            """
            class C : M() { override func F(): Any = "C" }
            class D : M(), I { override func F(): Any = "D" }
            func Use(a: A) = "${a.G()} ${a.F()}"
            func Main() { Print(Use(D())); Print(C().G()) }
            """,
            "D D\nM\n",
            options);
        AssertDiagnostics(options, "class C : M(); func Main() { }", "SILK2198 1:7: 'C' does not implement 'A.F(): Any'");
        AssertDiagnostics(options, "class C : M(), I; func Main() { }", "SILK2198 1:7: 'C' does not implement 'A.F(): Any'");
    }

    /// <summary>
    /// A syntax error can lose the type of a parameter of the interface member that a class leaves out. The compiler still ends.
    /// </summary>
    [Fact]
    public async Task ParameterTypeLostToSyntaxError_IsReportedOnce()
        => await Task.Run(static () => AssertDiagnostics(
            """
            class S(
            interface I { func F(s: S) }
            public abstract class A : I
            func Main() { }
            """,
            "SILK1007 2:1: Expected parameter name, got 'interface'")).WaitAsync(TimeSpan.FromSeconds(30));

    /// <summary>
    /// Asserts that <paramref name="program"/> prints <paramref name="expectedOutput"/>, both when it references
    /// <paramref name="library"/>, compiled as an assembly, and in one program with it.
    /// </summary>
    private static async Task AssertRunsWithLibraryAsync(string library, string program, string expectedOutput)
    {
        await AssertRunsAsync($"{library}\n{program}", expectedOutput);
        using var compiled = new SilkLibrary("Lib", $"{library}\nfunc Main() {{ }}");
        await AssertRunsAsync(program, expectedOutput, compiled.Options);
    }
}
