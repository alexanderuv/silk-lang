using static Silk.Integration.Tests.LibraryInterfaceTests;

namespace Silk.Integration.Tests;

/// <summary>
/// The abstract members that a <c>public abstract</c> class has for what it leaves out (runtime semantics 10.13) change nothing
/// about which member runs (rules 4.10 to 4.11): the programs print what they do without <c>public</c>.
/// </summary>
public sealed class LeftOutMemberSlotTests
{
    /// <summary>
    /// A base class implements a member like the one left out, which has a more specific type. An explicit implementation of the
    /// second leaves the first alone, also further down and after a class that overrides both.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_LeavesTheMemberOfTheBaseClass() => AssertRunsWithLibraryAsync(
        """
        public interface I1 { func F(): Any; let P: Any }
        public interface I2 { func F(): String; let P: String }
        public open class C0 : I1 { override func F(): Any = "c0m"; override let P: Any = "c0p" }
        public abstract class C2 : C0(), I2
        """,
        """
        open class C3 : C2(), I2 { override func I2.F(): String = "c3I2"; override let I2.P: String = "c3P2" }
        class C4 : C3()
        open class C5 : C3() { override func F(): Any = "c5"; override let P: Any = "p5" }
        class C6 : C5(), I1, I2 { override func F(): String = "c6"; override let P: String = "p6" }
        open class C7 : C2() { override func F(): String = "c7"; override let P: String = "p7" }
        class C8 : C7(), I2 { override func I2.F(): String = "c8I2"; override let I2.P: String = "c8P2" }
        func Show(c: C0) { Print("${(c as I1).F()} ${(c as I2).F()} ${c.F()} ${(c as I1).P} ${(c as I2).P} ${c.P}") }
        func Main() { Show(C3()); Show(C4()); Show(C5()); Show(C6()); Show(C7()); Show(C8()) }
        """,
        """
        c0m c3I2 c0m c0p c3P2 c0p
        c0m c3I2 c0m c0p c3P2 c0p
        c5 c3I2 c5 p5 c3P2 p5
        c6 c6 c6 p6 p6 p6
        c7 c7 c7 p7 p7 p7
        c7 c8I2 c7 p7 c8P2 p7

        """);

    /// <summary>
    /// A public member below an explicit implementation has a more specific type than the abstract member of the first class. .NET
    /// loads the classes further down, too.
    /// </summary>
    [Fact]
    public Task MoreSpecificMemberBelowAnExplicitImplementation_CanBeExtendedTwice() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface B { func F(): String; let P: String }
        public interface J : A, B { override func F(): String; override let P: String }
        public abstract class C0 : A
        public abstract class C1 : C0(), J { override func B.F() = "C1"; override let B.P = "P1" }
        """,
        """
        abstract class C2 : C1(), B { override func F() = "C2"; override let P = "P2" }
        abstract class C3 : C2(), A
        class C4 : C3(), J { override func J.F() = "C4"; override let J.P = "P4" }
        class C5 : C3()
        func Show(j: J) { Print("${j.F()} ${(j as A).F()} ${j.P} ${(j as B).P}") }
        func Main() { Show(C4()); Show(C5()) }
        """,
        """
        C4 C4 P4 P4
        C2 C2 P2 P2

        """);

    /// <summary>
    /// A property used on the abstract class is one that no other interface of the class overrides, as in one program. An
    /// interface can have nothing but the override.
    /// </summary>
    [Fact]
    public Task PropertyOnTheAbstractClass_IsNoOverriddenOne() => AssertRunsWithLibraryAsync(
        """
        public interface I { let F: Any }
        public interface K { let F: Any }
        public interface H : I { override let F: Any }
        public abstract class Z : H
        public abstract class A0 : Z(), K, I
        public interface O : I { override let F: String }
        public abstract class B0 : K, O
        """,
        """
        abstract class M0 : A0(), I
        abstract class Q : M0(), I { override var I.F: String get() = "q" }
        class C : Q() { override var F: String get() = "c" }
        class D : B0(), O { override let F = "d"; override let I.F: String = "e" }
        func Ua(a: A0) { Print(a.F) }
        func Ub(m: M0) { Print(m.F) }
        func Uc(b: B0) { Print("${b.F} ${b.F.Length}") }
        func Main() { Ua(C()); Ub(C()); Uc(D()) }
        """,
        """
        c
        c
        e 1

        """);

    /// <summary>
    /// The same for a method, also where the interface with the override comes after another in the header.
    /// </summary>
    [Fact]
    public Task MethodOnTheAbstractClass_IsNoOverriddenOne() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any }
        public interface K { func F(): Any }
        public interface H : A { override func F(): Any }
        public abstract class C0 : A, K, H
        """,
        """
        class C1 : C0(), A { override func F(): Any = "c"; override func A.F(): Any = "a" }
        func Use(c: C0) { Print(c.F()) }
        func Main() { Use(C1()) }
        """,
        """
        c

        """);

    /// <summary>
    /// A member of a base class is not specific enough for an interface that overrides another one with a more specific type, so
    /// the abstract class leaves both out.
    /// </summary>
    [Fact]
    public Task MemberThatIsNotSpecificEnough_ImplementsNothing() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface B { func F(): String; let P: String }
        public interface O : A { override func F(): String; override let P: String }
        public interface J : A, B { override func F(): String; override let P: String }
        public abstract class K0 { open func F(): Any = "K0"; open let P: Any = "P0" }
        public abstract class K1 : K0(), O, A
        public abstract class K2 : K1(), J
        """,
        """
        class K3 : K2() { override func F(): String = "K3"; override let P: String = "P3" }
        class K4 : K2(), A { override func A.F(): String = "K4"; override let A.P: String = "P4" }
        func Show(j: J, k: K0) { Print("${j.F()} ${(j as A).F()} ${(j as B).F()} ${k.F()} ${j.P} ${(j as A).P} ${(j as B).P} ${k.P}") }
        func Main() { Show(K3(), K3()); Show(K4(), K4()) }
        """,
        """
        K3 K3 K3 K3 P3 P3 P3 P3
        K4 K4 K4 K0 P4 P4 P4 P0

        """);

    /// <summary>
    /// The same goes for a member that a base class implements explicitly, and for one below an explicit implementation.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationThatIsNotSpecificEnough_IsReplaced() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface B { func F(): String; let P: String }
        public interface J : A, B { override func F(): String; override let P: String }
        public interface O : A { override func F(): String; override let P: String }
        public abstract class C0 : B, A { override func A.F(): Any = 0; override let A.P: Any = 0 }
        public abstract class D0 : A { override func A.F(): String = "D0"; override let A.P: String = "Q0" }
        public abstract class D1 : D0(), A { override func F(): Any = "D1"; override let P: Any = "Q1" }
        public abstract class D2 : D1(), O
        """,
        """
        abstract class C1 : C0(), J
        class C2 : C1(), B { override func B.F(): String = "C2"; override let B.P: String = "P2" }
        class D3 : D2() { override func F(): String = "D3"; override let P: String = "Q3" }
        func Main() {
            let j: J = C2()
            Print("${j.F()} ${(j as A).F()} ${(j as B).F()} ${j.P} ${(j as A).P} ${(j as B).P}")
            let o: O = D3()
            Print("${o.F()} ${(o as A).F()} ${o.P} ${(o as A).P}")
        }
        """,
        """
        C2 C2 C2 P2 P2 P2
        D3 D3 Q3 Q3

        """);

    /// <summary>
    /// The program cannot use the interface, so the override is one of the abstract member, and of the one that a base class
    /// declares.
    /// </summary>
    [Fact]
    public Task MemberOfAHiddenInterface_IsOverriddenWithThatOfTheBaseClass() => AssertRunsWithLibraryAsync(
        """
        internal interface I { func F(): String; let P: String }
        public open class C0 { open func F(): Any = "c0"; open let P: Any = "p0" }
        public abstract class C2 : C0(), I { func G() = "${(self as I).F()} ${(self as I).P}" }
        """,
        """
        open class C3 : C2() { override func F(): String = "c3 ${super.F()}"; override var P: String get() = "p3 ${super.P}" }
        class C4 : C3() { override func F(): String = "c4 ${super.F()}"; override var P: String get() = "p4 ${super.P}" }
        func Show(c: C2, b: C0) { Print("${c.G()} ${b.F()} ${b.P}") }
        func Main() { Show(C3(), C3()); Show(C4(), C4()) }
        """,
        """
        c3 c0 p3 p0 c3 c0 p3 p0
        c4 c3 c0 p4 p3 p0 c4 c3 c0 p4 p3 p0

        """);

    /// <summary>
    /// A subclass can implement an <c>abstract</c> member of the base class and the interface member with two others. With a third
    /// type, .NET loads the classes below, and an accessor that the property of the base class lacks changes nothing.
    /// </summary>
    [Fact]
    public Task AbstractMemberOfTheBaseClass_IsImplementedApart() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: Int)
        public open class Y(n: Int) : X(n)
        public class Z(n: Int) : Y(n)
        public interface I { func F(): Y; var Q: Int }
        public abstract class C0 { abstract func F(): X; open let Q: Int = 1 }
        public abstract class C2 : C0(), I
        """,
        """
        open class C3 : C2(), I { override func F(): X = X(3); override func I.F(): Y = Y(30); override var I.Q: Int = 300 }
        open class C4 : C3(), I { override func F(): Z = Z(4); override let Q: Int = 40 }
        open class C5 : C4()
        class C6 : C5()
        class C7 : C5(), I { override func I.F(): Z = Z(7) }
        class C8 : C2() { override func F(): Z = Z(8); override var Q: Int = 80 }
        func Show(c: C0) { let i = c as I; i.Q += 5; Print("${i.F().N} ${c.F().N} ${i.Q} ${c.Q}") }
        func Main() { Show(C3()); Show(C4()); Show(C6()); Show(C7()); Show(C8()) }
        """,
        """
        30 3 305 1
        4 4 305 40
        4 4 305 40
        7 4 305 40
        8 8 85 85

        """);

    /// <summary>
    /// A class can have a default for one of the interface members and leave out the others.
    /// </summary>
    [Fact]
    public Task DefaultForOneOfTheMembers_LeavesOutTheOthers() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface B { func F(): String; let P: String }
        public interface H : A { override func F(): Any = "H"; override var P: Any get() = "H" }
        public interface O : A { override func F(): String = "O"; override var P: String get() = "O" }
        public interface Q : A { override func F(): String; override let P: String }
        public interface J : A, B { override func F(): String; override let P: String }
        public abstract class C0 { open func F(): Any = "c0"; open let P: Any = "p0" }
        public abstract class C1 : C0(), A, J
        public abstract class C2 : C1(), O
        public abstract class D0 : A { override func F(): Any = "d0"; override let P: Any = "d0" }
        public abstract class D1 : D0(), H, Q
        """,
        """
        class C3 : C2() { override func F(): String = "c3"; override let P: String = "p3" }
        class D2 : D1() { override func F(): String = "d2"; override let P: String = "q2" }
        func Show(a: A) { Print("${a.F()} ${a.P}") }
        func Main() {
            let c = C3()
            Show(c); Print("${(c as B).F()} ${(c as J).F()} ${(c as O).F()} ${(c as C0).F()} ${(c as B).P} ${(c as C0).P}")
            let d = D2()
            Show(d); Print("${(d as D0).F()} ${(d as D0).P}")
        }
        """,
        """
        c3 p3
        c3 c3 c3 c3 p3 p3
        d2 q2
        d2 q2

        """);

    /// <summary>
    /// The abstract class first leaves the member out with a type that a default in the subclass has too. That one still runs for
    /// its own interface.
    /// </summary>
    [Fact]
    public Task DefaultWithTheTypeOfTheFirstAbstractMember_RunsBesideTheExplicitOne() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface K { func F(): Any = "K"; var P: Any get() = "KP" }
        public interface O : A { override func F(): String; override let P: String }
        public abstract class C0 : A
        public abstract class C1 : C0(), O
        """,
        """
        class C2 : C1(), K, O { override func O.F(): String = "O"; override let O.P: String = "OP" }
        func Main() { let c = C2(); Print("${(c as A).F()} ${(c as K).F()} ${(c as O).F()} ${(c as A).P} ${(c as K).P} ${(c as O).P}") }
        """,
        """
        O K O OP KP OP

        """);
}
