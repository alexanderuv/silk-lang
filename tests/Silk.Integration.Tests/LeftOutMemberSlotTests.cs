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
    /// A use on the abstract class means a member that no other interface of the class overrides, as in one program.
    /// </summary>
    [Fact]
    public Task UseOnTheAbstractClass_MeansNoOverriddenMember() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any; let P: Any }
        public interface K { func F(): Any; let P: Any }
        public interface H : I { override func F(): Any; override let P: Any }
        public abstract class Z : H
        public abstract class A0 : Z(), K, I
        public interface O : I { override func F(): String; override let P: String }
        public abstract class B0 : K, O
        """,
        """
        abstract class M0 : A0(), I
        abstract class Q : M0(), I { override func I.F() = "q"; override var I.P: String get() = "qp" }
        class C : Q() { override func F() = "c"; override var P: String get() = "cp" }
        class D : B0(), O { override func F() = "d"; override let P = "dp"; override func I.F() = "e"; override let I.P = "ep" }
        func UseA(a: A0) = "${a.F()} ${a.P}"
        func UseM(m: M0) = "${m.F()} ${m.P}"
        func UseB(b: B0) = "${b.F().Length} ${b.F()} ${b.P}"
        func Main() { Print(UseA(C())); Print(UseM(C())); Print(UseB(D())) }
        """,
        """
        c cp
        c cp
        1 e ep

        """);
}
