using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The abstract members that an abstract class has for what it leaves out, beside like members of its base classes and interfaces.
/// </summary>
public sealed class LeftOutMemberSlotTests
{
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
    /// A property used on the abstract class is its own, whichever interfaces have one like it and override each other's.
    /// </summary>
    [Fact]
    public Task PropertyOnTheAbstractClass_IsItsOwn() => AssertRunsWithLibraryAsync(
        """
        public interface I { let F: Any }
        public interface K { let F: Any }
        public interface H : I { override let F: Any }
        public abstract class Z : H
        public abstract class A0 : Z(), K, I
        public interface O : I { override let F: String }
        public abstract class B0 : K, O { abstract override let F: String }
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
        d 1
        f

        """);

    /// <summary>
    /// The same for a method, also where the interface with the override comes after another in the header.
    /// </summary>
    [Fact]
    public Task MethodOnTheAbstractClass_IsItsOwn() => AssertRunsWithLibraryAsync(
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
    /// the abstract class leaves both out. So does one that implements the more general interface, publicly or explicitly.
    /// </summary>
    [Fact]
    public Task MemberThatIsNotSpecificEnough_ImplementsNothing() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; let P: Any }
        public interface B { func F(): String; let P: String }
        public interface O : A { override func F(): String; override let P: String }
        public interface J : A, B { override func F(): String; override let P: String }
        public abstract class K0 { open func F(): Any = "K0"; open let P: Any = "P0" }
        public abstract class K1 : K0(), O, A { abstract override func F(): String; abstract override let P: String }
        public abstract class K2 : K1(), J
        public abstract class D0 : A { override func A.F(): String = "D0"; override let A.P: String = "Q0" }
        public abstract class D1 : D0(), A { override func F(): Any = "D1"; override let P: Any = "Q1" }
        public abstract class D2 : D1(), O { abstract override func F(): String; abstract override let P: String }
        """,
        """
        class K3 : K2() { override func F(): String = "K3"; override let P: String = "P3" }
        class D3 : D2() { override func F(): String = "D3"; override let P: String = "Q3" }
        func Show(o: O) { Print("${o.F()} ${(o as A).F()} ${o.P} ${(o as A).P}") }
        func Main() { let k = K3(); Show(k); Print("${(k as B).F()} ${(k as K0).F()} ${(k as B).P} ${(k as K0).P}"); Show(D3()) }
        """,
        """
        K3 K3 P3 P3
        K3 K3 P3 P3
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
        public abstract class C2 : C0(), I { abstract override func F(): String; abstract override let P: String; func G() = "${(self as I).F()} ${(self as I).P}" }
        public abstract class D0 { abstract func F(): Any; abstract let P: Any }
        public abstract class D1 : D0(), I { abstract override func F(): String; abstract override let P: String; func G() = "${(self as I).F()} ${(self as I).P}" }
        """,
        """
        open class C3 : C2() { override func F(): String = "c3"; override var P: String get() = "p3" }
        class C4 : C3() { override func F(): String = "c4 ${super.F()}"; override var P: String get() = "p4 ${super.P}" }
        func Show(c: C2, b: C0) { Print("${c.G()} ${b.F()} ${b.P}") }
        abstract class D2 : D1() { override let P: String = "q2" }
        class D3 : D2() { override func F(): String = "d3" }
        func Main() { Show(C3(), C3()); Show(C4(), C4()); let d = D3(); Print("${d.G()} ${(d as D0).F()} ${(d as D0).P}") }
        """,
        """
        c3 p3 c3 p3
        c4 c3 p4 p3 c4 c3 p4 p3
        d3 q2 d3 q2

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
        public abstract class C1 : C0(), A, J { abstract override func F(): String; abstract override let P: String }
        public abstract class C2 : C1(), O
        public abstract class D0 : A { override func F(): Any = "d0"; override let P: Any = "d0" }
        public abstract class D1 : D0(), H, Q { abstract override func F(): String; abstract override let P: String }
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
        public abstract class C2 : C1(), O { abstract override func F(): String; abstract override let P: String }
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
    /// explicitly. The class still has the abstract member for both.
    /// </summary>
    [Fact]
    public Task MemberLeftOutForTwoInterfaces_StaysBelowAnExplicitImplementation() => AssertRunsWithLibraryAsync(
        """
        public open class X(let N: Int)
        public open class Y(n: Int) : X(n)
        public class Z(n: Int) : Y(n)
        public interface A { func F(): Z; let P: Z }
        public interface B { func F(): Y; let P: Y }
        public open class C0 { open func F(): X = X(0); open let P: X = X(1) }
        public abstract class C1 : C0(), A, B { abstract override func F(): Z; abstract override let P: Z }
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
    /// The base class has an <c>abstract</c> member itself. One of the library or of the program implements both.
    /// </summary>
    [Fact]
    public Task AbstractMemberOfTheBaseClass_IsOverriddenToo() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): String; let P: String }
        public abstract class C0 { abstract func F(): Any; abstract let P: Any }
        public abstract class C1 : C0(), I { abstract override func F(): String; abstract override let P: String }
        public abstract class C2 : C1() { override func F(): String = "c2"; override let P: String = "p2" }
        public abstract class D2 : C1(), I { override func I.F(): String = "i2"; override let I.P: String = "q2" }
        """,
        """
        class C3 : C2()
        class D3 : D2() { override func F(): String = "d3"; override let P: String = "r3" }
        func Show(c: C1) { Print("${(c as C0).F()} ${(c as I).F()} ${(c as C0).P} ${(c as I).P}") }
        func Main() { Show(C3()); Show(D3()) }
        """,
        """
        c2 c2 p2 p2
        d3 i2 r3 q2

        """);

    /// <summary>
    /// A class of C# that can be created and has the interfaces with the overrides implements them all, as its compiler has
    /// checked. A subclass can override its members, but does not have to.
    /// </summary>
    [Fact]
    public async Task ClassOfAnotherLanguageWithTheInterfaces_ImplementsTheOverriddenMembers()
    {
        using var interfaces = new SilkLibrary(
            "Lib",
            """
            public interface P { let Origin: Any }
            public interface P2 : P { override let Origin: String }
            public interface Q { func Load(): Any }
            public interface Q2 : Q { override func Load(): String }
            func Main() { }
            """,
            TestReferences.WithLibrary);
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
}
