using Silk.Testing;
using static Silk.Integration.Tests.LibraryDefaultTests;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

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
    /// The member of the base class overrides that of another one with a more specific type. A call through either still runs it.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_LeavesBothMembersOfTheBaseClasses() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: Int)
        public open class Y(n: Int) : X(n)
        public interface I2 { func F(): Y; let P: Y }
        public open class C0 { open func F(): Any = 0; open let P: Any = 0 }
        public open class C1 : C0() { override func F(): X = X(1); override let P: X = X(10) }
        public abstract class C2 : C1(), I2
        """,
        """
        class C3 : C2(), I2 { override func I2.F(): Y = Y(3); override let I2.P: Y = Y(30) }
        open class C4 : C2(), I2 { override func F(): X = X(4); override let P: X = X(40); override func I2.F(): Y = Y(5); override let I2.P: Y = Y(50) }
        class C5 : C4() { override func F(): X = X(6); override let P: X = X(60) }
        class C6 : C2() { override func F(): Y = Y(7); override let P: Y = Y(70) }
        func Show(c: C2) { Print("${((c as C0).F() as X).N} ${(c as C1).F().N} ${(c as I2).F().N} ${((c as C0).P as X).N} ${(c as C1).P.N} ${(c as I2).P.N}") }
        func Main() { Show(C3()); Show(C4()); Show(C5()); Show(C6()) }
        """,
        """
        1 1 3 10 10 30
        4 4 5 40 40 50
        6 6 5 60 60 50
        7 7 7 70 70 70

        """);

    /// <summary>
    /// A class between two abstract ones overrides the member for the first, so that is what the explicit implementation for the
    /// second leaves alone.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_LeavesTheOverrideOfTheFirstAbstractMember() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: Int)
        public open class Y(n: Int) : X(n)
        public interface B { func F(): X; let P: X }
        public interface E { func F(): Y; let P: Y }
        public open class C0 { open func F(): Any = "c0"; open let P: Any = "p0" }
        public abstract class C2 : C0(), B
        public abstract class C3 : C2() { override func F(): X = X(3); override let P: X = X(30) }
        public abstract class C4 : C3(), E
        """,
        """
        class C5 : C4(), E { override func E.F(): Y = Y(5); override let E.P: Y = Y(50) }
        func Main() {
            let c = C5()
            Print("${((c as C0).F() as X).N} ${c.F().N} ${(c as B).F().N} ${(c as E).F().N}")
            Print("${((c as C0).P as X).N} ${c.P.N} ${(c as B).P.N} ${(c as E).P.N}")
        }
        """,
        """
        3 3 3 5
        30 30 30 50

        """);

    /// <summary>
    /// A public member below an explicit implementation has a more specific type than the abstract member of the first class. .NET
    /// loads the classes further down, too. Each has a program of its own: .NET also loaded those with both before.
    /// </summary>
    [Theory]
    [InlineData("func F()", "func {0}F()", "F()")]
    [InlineData("let F", "let {0}F", "F")]
    public Task MoreSpecificMemberBelowAnExplicitImplementation_CanBeExtendedTwice(string member, string named, string use)
    {
        var (own, ofB, ofJ) = (string.Format(named, ""), string.Format(named, "B."), string.Format(named, "J."));
        return AssertRunsWithLibraryAsync(
            $$"""
            public interface A { {{member}}: Any }
            public interface B { {{member}}: String }
            public interface J : A, B { override {{member}}: String }
            public abstract class C0 : A
            public abstract class C1 : C0(), J { override {{ofB}}: String = "C1" }
            """,
            $$"""
            abstract class C2 : C1(), B { override {{own}}: String = "C2" }
            abstract class C3 : C2(), A
            class C4 : C3(), J { override {{ofJ}}: String = "C4" }
            class C5 : C3()
            func Show(j: J) { Print("${j.{{use}}} ${(j as A).{{use}}}") }
            func Main() { Show(C4()); Show(C5()) }
            """,
            """
            C4 C4
            C2 C2

            """);
    }

    /// <summary>
    /// A property used on the abstract class is one that no other interface of the class overrides, as in one program. An
    /// interface can have nothing but the override, or declare nothing at all and extend that one.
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
        public interface L { let F: Any }
        public interface E : H
        public abstract class D0 : L, E
        """,
        """
        abstract class M0 : A0(), I
        abstract class Q : M0(), I { override var I.F: String get() = "q" }
        class C : Q() { override var F: String get() = "c" }
        class D : B0(), O { override let F = "d"; override let I.F: String = "e" }
        class D1 : D0(), H { override let F: Any = "f"; override let H.F: Any = "h" }
        func Ua(a: A0) { Print(a.F) }
        func Ub(m: M0) { Print(m.F) }
        func Uc(b: B0) { Print("${b.F} ${b.F.Length}") }
        func Ud(d: D0) { Print(d.F) }
        func Main() { Ua(C()); Ub(C()); Uc(D()); Ud(D1()) }
        """,
        """
        c
        c
        e 1
        f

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
    /// The type of the member can also be specific enough for the interface member that the other interface overrides.
    /// </summary>
    [Fact]
    public Task MemberWithATypeBetweenThoseOfTheInterfaces_ImplementsNothing() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: String)
        public class Y(n: String) : X(n)
        public interface A { func F(): Any; let P: Any }
        public interface B : A { override func F(): Y; override let P: Y }
        public abstract class C0 { open func F(): X = X("c0"); open let P: X = X("p0") }
        public abstract class C1 : C0(), B
        """,
        """
        class C2 : C1(), B { override func B.F(): Y = Y("c2"); override let B.P: Y = Y("p2") }
        class C3 : C1(), B { override func F(): X = X("c3"); override let P: X = X("p3"); override func B.F(): Y = Y("b3"); override let B.P: Y = Y("q3") }
        func Show(b: B, c: C0) { Print("${b.F().N} ${((b as A).F() as X).N} ${c.F().N} ${b.P.N} ${((b as A).P as X).N} ${c.P.N}") }
        func Main() { Show(C2(), C2()); Show(C3(), C3()) }
        """,
        """
        c2 c2 c0 p2 p2 p0
        b3 b3 c3 q3 q3 p3

        """);

    /// <summary>
    /// The base class can also implement the general interface itself, with a more specific type than that one needs. The types
    /// can be an interface of .NET and <c>String</c>.
    /// </summary>
    [Fact]
    public Task MemberThatImplementsTheGeneralInterface_ImplementsNoSpecificOne() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: String)
        public class Y(n: String) : X(n)
        public interface A { func F(): Any; let P: Any }
        public interface B : A { override func F(): Y; override let P: Y }
        public open class C0 : A { override func F(): X = X("c0"); override let P: X = X("p0") }
        public abstract class C1 : C0(), B
        public interface I { func F(): System.IComparable; let P: System.IComparable }
        public interface J : I { override func F(): String; override let P: String }
        public open class D0 { open func F(): System.IComparable = "d0"; open let P: System.IComparable = "q0" }
        public abstract class D1 : D0(), J
        """,
        """
        class C2 : C1(), B { override func B.F(): Y = Y("c2"); override let B.P: Y = Y("p2") }
        class C3 : C1(), B { override func F(): X = X("c3"); override let P: X = X("p3"); override func B.F(): Y = Y("b3"); override let B.P: Y = Y("q3") }
        class D2 : D1(), J { override func J.F(): String = "d2"; override let J.P: String = "q2" }
        func Show(b: B, c: C0) { Print("${b.F().N} ${c.F().N} ${b.P.N} ${c.P.N}") }
        func Main() { Show(C2(), C2()); Show(C3(), C3()); let d = D2(); Print("${(d as J).F()} ${(d as D0).F()} ${(d as J).P} ${(d as D0).P}") }
        """,
        """
        c2 c0 p2 p0
        b3 c3 q3 p3
        d2 d0 q2 q0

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
    /// declares, <c>abstract</c> or not.
    /// </summary>
    [Fact]
    public Task MemberOfAHiddenInterface_IsOverriddenWithThatOfTheBaseClass() => AssertRunsWithLibraryAsync(
        """
        internal interface I { func F(): String; let P: String }
        public open class C0 { open func F(): Any = "c0"; open let P: Any = "p0" }
        public abstract class C2 : C0(), I { func G() = "${(self as I).F()} ${(self as I).P}" }
        public abstract class D0 { abstract func F(): Any; abstract let P: Any }
        public abstract class D1 : D0(), I { func G() = "${(self as I).F()} ${(self as I).P}" }
        """,
        """
        open class C3 : C2() { override func F(): String = "c3 ${super.F()}"; override var P: String get() = "p3 ${super.P}" }
        class C4 : C3() { override func F(): String = "c4 ${super.F()}"; override var P: String get() = "p4 ${super.P}" }
        func Show(c: C2, b: C0) { Print("${c.G()} ${b.F()} ${b.P}") }
        abstract class D2 : D1() { override let P: String = "q2" }
        class D3 : D2() { override func F(): String = "d3" }
        func Main() { Show(C3(), C3()); Show(C4(), C4()); let d = D3(); Print("${d.G()} ${(d as D0).F()} ${(d as D0).P}") }
        """,
        """
        c3 c0 p3 p0 c3 c0 p3 p0
        c4 c3 c0 p4 p3 p0 c4 c3 c0 p4 p3 p0
        d3 q2 d3 q2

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

    /// <summary>
    /// An interface takes the default away that a base class has for the abstract member, so a class leaves the member out again,
    /// with a more specific type. .NET loads the classes further down.
    /// </summary>
    [Fact]
    public Task DefaultThatAnInterfaceTakesAway_IsLeftOutAgain() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface H : A { override func F(): Any = "H"; override var P: Any get() = "HP" }
        public interface O : H { override func F(): String; override let P: String }
        public abstract class C0 : A
        public abstract class C1 : C0(), H
        public abstract class C2 : C1(), O
        public abstract class C3 : C2() { override func F(): String = "c3"; override let P: String = "p3" }
        """,
        """
        abstract class C4 : C3(), A
        open class C5 : C4(), O { override func O.F(): String = "c5"; override let O.P: String = "p5" }
        class C6 : C5()
        func Main() { let c = C6(); Print("${(c as A).F()} ${(c as O).F()} ${(c as C3).F()} ${(c as A).P} ${(c as O).P} ${(c as C3).P}") }
        """,
        """
        c5 c5 c3 p5 p5 p3

        """);

    /// <summary>
    /// Two interfaces have the member with different types, and the library implements the one with the more specific type
    /// explicitly. The member of the base class then leads to the abstract one for the other interface.
    /// </summary>
    [Fact]
    public Task SecondAbstractMember_TakesTheMemberOfTheBaseClassOver() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: Int)
        public open class Y(n: Int) : X(n)
        public class Z(n: Int) : Y(n)
        public interface A { func F(): Z; let P: Z }
        public interface B { func F(): Y; let P: Y }
        public open class C0 { open func F(): X = X(0); open let P: X = X(1) }
        public abstract class C1 : C0(), A, B
        public abstract class C2 : C1(), A { override func A.F(): Z = Z(2); override let A.P: Z = Z(3) }
        """,
        """
        class C3 : C2(), A, B { override func F(): Z = Z(4); override let P: Z = Z(5); override func B.F(): Y = Y(6); override let B.P: Y = Y(7) }
        func Main() { let c = C3(); Print("${(c as A).F().N} ${(c as B).F().N} ${(c as C0).F().N} ${(c as A).P.N} ${(c as B).P.N} ${(c as C0).P.N}") }
        """,
        """
        4 6 4 5 7 5

        """);

    /// <summary>
    /// One interface has a default, and another one overrides the same member without a body, so the class leaves it out and a
    /// subclass can have two members.
    /// </summary>
    [Fact]
    public Task DefaultBesideAnAbstractOverride_IsLeftOut() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface O : A { override func F(): String; override let P: String }
        public interface J : A { override func F(): String = "J"; override var P: String get() = "JP" }
        public open class C0 : A { override func F(): Any = "c0"; override let P: Any = "p0" }
        public abstract class C1 : C0(), O, J
        """,
        """
        class C3 : C1(), O { override func F(): Any = "c3"; override let P: Any = "p3"; override func O.F(): String = "o3"; override let O.P: String = "q3" }
        func Main() { let c = C3(); Print("${(c as A).F()} ${(c as J).F()} ${(c as C0).F()} ${(c as A).P} ${(c as J).P} ${(c as C0).P}") }
        """,
        """
        o3 o3 c3 q3 q3 p3

        """);

    /// <summary>
    /// An explicit implementation of the interface member does not implement an <c>abstract</c> one of the base class.
    /// </summary>
    [Theory]
    [InlineData("class D : C1(), I { override func I.F() = \"\" }", "SILK2198 1:7: 'D' does not implement 'C0.F(): Any'")]
    [InlineData("class D : C2()", "SILK2198 1:7: 'D' does not implement 'C0.F(): Any'")]
    [InlineData("class D : B1(), B { override let B.P = \"\" }", "SILK2198 1:7: 'D' does not implement 'B0.P: Any'")]
    public void AbstractMemberOfTheBaseClass_NeedsAPublicImplementation(string program, string expected)
        => AssertDiagnosticsAsInOneProgram(
            """
            public interface I { func F(): String }
            public abstract class C0 { abstract func F(): Any }
            public abstract class C1 : C0(), I
            public abstract class C2 : C1(), I { override func I.F(): String = "" }
            public interface A { let P: Any }
            public interface B : A { override let P: String }
            public abstract class B0 : A { abstract override let P: Any }
            public abstract class B1 : B0(), B
            """,
            program,
            expected);

    /// <summary>
    /// A public member implements both, in the library or below an explicit implementation.
    /// </summary>
    [Fact]
    public Task AbstractMemberOfTheBaseClass_IsImplementedByAPublicOne() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): String; let P: String }
        public abstract class C0 { abstract func F(): Any; abstract let P: Any }
        public abstract class C1 : C0(), I
        public abstract class C2 : C1() { override func F(): String = "c2"; override let P: String = "p2" }
        public abstract class D2 : C1(), I { override func I.F(): String = "i2"; override let I.P: String = "q2" }
        """,
        """
        class C3 : C2()
        class D3 : D2() { override func F(): Any = "d3"; override let P: Any = "r3" }
        func Show(c: C1) { Print("${(c as C0).F()} ${(c as I).F()} ${(c as C0).P} ${(c as I).P}") }
        func Main() { Show(C3()); Show(D3()) }
        """,
        """
        c2 c2 p2 p2
        d3 i2 r3 q2

        """);

    /// <summary>
    /// The program extends a class of the library with an explicit implementation for one left-out member, beside another such
    /// member or beside a public one that overrides only that of the base class.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationInTheLibrary_StaysBesideTheOthers() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: Int)
        public class Z(n: Int) : X(n)
        public interface A { func F(): X; let P: X }
        public interface B { func F(): Z; let P: Z }
        public abstract class C1 : B
        public abstract class C2 : C1(), B, A { override func B.F(): Z = Z(2); override let B.P: Z = Z(20) }
        public open class D0 { open func F(): Any = 0; open let P: Any = 0 }
        public abstract class D1 : D0(), B
        public open class D2 : D1(), B { override func B.F(): Z = Z(4); override let B.P: Z = Z(40) }
        public open class D3 : D2() { override func F(): Any = 3; override let P: Any = 30 }
        """,
        """
        class C3 : C2(), A { override func A.F(): X = X(5); override let A.P: X = X(50) }
        public abstract class D4 : D3(), A
        class D5 : D4(), A { override func A.F(): X = X(6); override let A.P: X = X(60) }
        func Show(a: A, b: B) { Print("${a.F().N} ${b.F().N} ${a.P.N} ${b.P.N}") }
        func Main() { Show(C3(), C3()); let d = D5(); Show(d, d); Print("${(d as D0).F()} ${(d as D0).P}") }
        """,
        """
        5 2 50 20
        6 4 60 40
        3 30

        """);

    private const string LoaderInterfaces = """
        public interface P { let Origin: Any }
        public interface P2 : P { override let Origin: String }
        public interface Q { func Load(): Any }
        public interface Q2 : Q { override func Load(): String }
        public interface J : P2, Q2 { override var P2.Origin: String get() = "j"; override func Q2.Load() = "j" }
        """;

    private const string LoaderMain = """
        func Main() {
            let b = B()
            Print("${(b as P).Origin} ${(b as P2).Origin} ${(b as Q).Load()} ${(b as Q2).Load()} ${b.Origin} ${b.Load()}")
        }
        """;

    /// <summary>
    /// A class of C# has the members that the left out ones override. An explicit implementation runs for both interfaces and
    /// leaves the members of the C# class alone, wherever a class of the library first has the interfaces.
    /// </summary>
    [Theory]
    [InlineData("public abstract class K : Tape(), P2, Q2")]
    [InlineData("public abstract class K0 : Tape(), P2, Q2\npublic abstract class K : K0(), P2, Q2")]
    [InlineData("public open class K0 : Tape(), P, Q\npublic abstract class K : K0(), P2, Q2")]
    [InlineData("public abstract class K0 : Tape(), P, Q\npublic abstract class K : K0(), P2, Q2")]
    public Task ExplicitImplementationOverAMemberOfADotNetClass_RunsForBothInterfaces(string classes) => AssertRunsWithLibraryAsync(
        $"{LoaderInterfaces}\n{classes}",
        $$"""
        class B : K(), P2, Q2 { override let P2.Origin: String = "b"; override func Q2.Load(): String = "b" }
        {{LoaderMain}}
        """,
        "b b b b Tape.Origin Tape.Load\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// So does an explicit default.
    /// </summary>
    [Theory]
    [InlineData("public abstract class K : Tape(), P2, Q2")]
    [InlineData("public abstract class K0 : Tape(), P2, Q2\npublic abstract class K : K0(), P2, Q2")]
    public Task ExplicitDefaultOverAMemberOfADotNetClass_RunsForBothInterfaces(string classes) => AssertRunsWithLibraryAsync(
        $"{LoaderInterfaces}\n{classes}", $"class B : K(), J\n{LoaderMain}", "j j j j Tape.Origin Tape.Load\n", TestReferences.WithLibrary);

    /// <summary>
    /// But it does not replace what a class of the library implements with the members of the C# class, which do not fit.
    /// </summary>
    [Theory]
    [InlineData("public open class K0 : Tape(), P, Q\npublic abstract class K : K0(), P2, Q2")]
    [InlineData("public abstract class K0 : Tape(), P, Q\npublic abstract class K : K0(), P2, Q2")]
    public void ExplicitDefaultBesideAnImplementationWithAMemberOfADotNetClass_IsAnError(string classes) => AssertDiagnosticsAsInOneProgram(
        TestReferences.WithLibrary,
        $"{LoaderInterfaces}\n{classes}",
        "class B : K(), J",
        "SILK2198 1:7: 'B' does not implement 'P2.Origin: String' and 'Q2.Load(): String'");

    /// <summary>
    /// A class of C# that can be created and has the interfaces with the overrides implements them all, as its compiler has
    /// checked. A subclass can override its members, but does not have to.
    /// </summary>
    [Fact]
    public async Task ClassOfAnotherLanguageWithTheInterfaces_ImplementsTheOverriddenMembers()
    {
        using var interfaces = new SilkLibrary("Lib", $"{LoaderInterfaces}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", "import System\npublic open class M : DubbedTape(), P2, Q2\nfunc Main() { }", interfaces.Options);
        await AssertRunsAsync(
            """
            class A : M()
            class B : M() { override let Origin: String = "b"; override func Load(): String = "b" }
            func Show(m: M) { let origin: String = (m as P2).Origin; let text: String = (m as Q2).Load(); Print("${(m as P).Origin} $origin ${(m as Q).Load()} $text") }
            func Main() { Show(A()); Show(B()) }
            """,
            "DubbedTape.Origin DubbedTape.Origin DubbedTape.Load DubbedTape.Load\nb b b b\n",
            dotNet.Options);
    }

    /// <summary>
    /// An abstract class of C# below the one of the library that leaves the members out implements none of them, also if it lists
    /// the interfaces again: the abstract members of the library's class are enough for its compiler.
    /// </summary>
    [Theory]
    [InlineData("Own", "class B : M(), P2, Q2 { override let P2.Origin: String = \"b\"; override func Q2.Load(): String = \"b\" }", "b b b b Own.Origin Own.Load")]
    [InlineData("Own", "class B : M(), J", "j j j j Own.Origin Own.Load")]
    [InlineData("Tape", "class B : M(), P2, Q2 { override let P2.Origin: String = \"b\"; override func Q2.Load(): String = \"b\" }", "b b b b Tape.Origin Tape.Load")]
    [InlineData("Tape", "class B : M(), J", "j j j j Tape.Origin Tape.Load")]
    public async Task AbstractClassOfAnotherLanguageThatListsTheInterfacesAgain_LeavesTheMembersOut(string baseClass, string program, string output)
    {
        using var library = new SilkLibrary(
            "Lib",
            $$"""
            {{LoaderInterfaces}}
            public open class Own { open let Origin: Any = "Own.Origin"; open func Load(): Any = "Own.Load" }
            public abstract class K : {{baseClass}}(), P2, Q2
            func Main() { }
            """,
            TestReferences.WithLibrary);
        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", "public abstract class M : K(), P2, Q2\nfunc Main() { }", library.Options);
        await AssertRunsAsync($"{program}\n{LoaderMain}", $"{output}\n", dotNet.Options);
    }

    /// <summary>
    /// An explicit implementation also runs for both interfaces where the C# class has the one with the overridden members. The
    /// class of the library still leaves out the overrides, which the members of the C# class do not fit.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationOverOneOfADotNetClass_RunsForBothInterfaces() => AssertRunsWithLibraryAsync(
        """
        public interface Text : ILoader { override let Origin: String; override func Load(): String }
        public abstract class K : Loader(), Text
        """,
        """
        class A : K(), Text { override let Text.Origin: String = "a"; override func Text.Load(): String = "a" }
        abstract class M : K()
        class B : M(), Text { override let Origin: String = "b"; override func Text.Load(): String = "B" }
        func Show(k: K) { Print("${(k as ILoader).Origin} ${(k as Text).Origin} ${(k as ILoader).Load()} ${(k as Text).Load()} ${(k as Loader).Origin} ${(k as Loader).Load()}") }
        func Main() { Show(A()); Show(B()) }
        """,
        "a a a a 42 43\nb b B B b 43\n",
        TestReferences.WithLibrary);
}
