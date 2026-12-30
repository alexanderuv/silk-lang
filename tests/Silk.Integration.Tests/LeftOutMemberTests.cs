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
        public abstract class B : A(), M { abstract override var P: Int; func H() { P += 1; Print((self as T).P) } }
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
        public abstract class A : I, K { abstract override func F(): String; abstract override let P: String }
        public abstract class First : I { func G() = "${(self as I).F()} ${(self as I).P}" }
        public abstract class Second : First(), K { abstract override func F(): String; abstract override let P: String }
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

    /// <summary>
    /// The class inherits an <c>open</c> member that is not specific enough for the interface, so it declares the one that it leaves out.
    /// </summary>
    [Fact]
    public Task MemberOfABaseClass_IsOverriddenByTheMoreSpecificOne() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): String; let P: String; var Q: Int }
        public open class O { open func F(): Any = "O"; open let P: Any = "OP"; open let Q: Int = 1 }
        public abstract class A : O(), I {
            abstract override func F(): String
            abstract override let P: String
            abstract override var Q: Int
            func G() = "${(self as I).F()} ${(self as I).P} ${(self as O).F()} ${(self as I).Q}"
        }
        """,
        """
        open class C : A() { override func F(): String = "c"; override let P: String = "cp"; override var Q: Int = 5 }
        class D : C() { override func F() = "d" }
        func Main() { Print(C().G()); Print(D().G()) }
        """,
        """
        c cp c 5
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
    /// The members have the name of a method of <c>Any</c> or of the class.
    /// </summary>
    [Fact]
    public Task NameThatOnlyTheClassCouldTakeOtherwise_IsOverridden() => AssertRunsWithLibraryAsync(
        """
        public interface I { func ToString(x: Int): String; func Finalize(x: Int): Int; func A(): Int }
        public abstract class A : I { func G() = "${ToString(3)} ${Finalize(4)} ${A()}" }
        """,
        """
        class C : A() { override func ToString(x: Int) = "t$x"; override func Finalize(x: Int) = x; override func A() = 7 }
        func Main() { Print(C().G()) }
        """,
        """
        t3 4 7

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
        public interface I { func F(): Int; var P: Int; func N(): String? }
        public abstract class A : I
        """,
        """
        class C : A() { override func F() = 1; override var P: Int = 3; override func N(): String? = null }
        abstract class B : A() { func G() = F() + P }
        class D : B() { override func F() = 8; override var P: Int = 1; override func N(): String? = "n" }
        func Use(a: A) { a.P = a.P + a.F(); a.P += 1; Print("${a.P} ${a.N()}"); Print("${a.N()}") }
        func Main() { Use(C()); Print(D().G()) }
        """,
        """
        5 null
        null
        9

        """);

    /// <summary>
    /// An explicit implementation below the override is for the interface only, not for the member of the abstract class.
    /// </summary>
    [Fact]
    public Task CallOnTheAbstractClass_RunsTheOverride() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any }
        public abstract class A : I
        public open class P : A() { override func F(): Any = "P" }
        """,
        """
        class E : P(), I { override func I.F(): Any = "E" }
        func Show(a: A) { Print("${a.F()} ${(a as I).F()}") }
        func Main() { Show(E()); Show(P()) }
        """,
        """
        P E
        P P

        """);

    [Fact]
    public Task MemberOfTwoInterfaces_IsUsedOnTheAbstractClass() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): Int; let P: Any }
        public interface O { func F(): Int; let P: String }
        public abstract class Base : B, O { abstract override let P: String }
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
    /// The class has the members that it leaves out, so a call finds them with its others and before those of its base classes.
    /// </summary>
    [Fact]
    public Task MemberLeftOut_IsAnOverloadOfTheClass() => AssertRunsWithLibraryAsync(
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
        int any any

        """);

    [Fact]
    public Task LikeMemberOfAnotherInterface_SaysMoreInTheSubclass() => AssertRunsWithLibraryAsync(
        """
        public interface I { let P: Any; func F(): Any }
        public abstract class A : I
        """,
        """
        interface V { var P: Any; func F(): String }
        abstract class B : A(), V { abstract override var P: Any; abstract override func F(): String; func G() { P = "$P${F().Length}"; Print(P) } }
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
        class D : B() { override func F() = "d"; override let P = "dp" }
        class E : C() { override func F() = "e"; override let P = "ep" }
        func Main() { Print(D().G()); Print(E().G()) }
        """,
        """
        3 4 d dp
        3 4 e ep

        """);

    /// <summary>
    /// The class leaves out only the method of 'K'. If it lists 'I' again, .NET would take that for the member of 'I' as well, although a
    /// base class implements this explicitly.
    /// </summary>
    [Theory]
    [InlineData("let W: Any", "let I.W: Any", "I, K", "get_W", "W")]
    [InlineData("let W: Any", "let I.W: Any", "K", "get_W", "W")]
    [InlineData("func F(): Any", "func I.F(): Any", "K", "F", "F()")]
    public async Task ExplicitImplementation_RunsBesideTheMember(string member, string implementation, string listed, string method, string use)
    {
        var root = $"public interface I {{ {member} }}\npublic open class Root : I {{ override {implementation} = \"root\" }}";
        var @class = $"public interface K {{ func {method}(): Any }}\npublic abstract class A : Root(), {listed}";
        var program = $$"""
            class C : A() { override func {{method}}(): Any = "c" }
            func Show(i: I, k: K) { Print("${i.{{use}}} ${k.{{method}}()}") }
            func Main() { Show(C(), C()) }
            """;
        await AssertRunsWithLibraryAsync($"{root}\n{@class}", program, "root c\n");
        await LibraryInterfaceTests.AssertRunsWithLibrariesAsync([root, @class], program, "root c\n");
    }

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
    /// A class between implements the member explicitly. That leaves the one of the abstract class above, which also implements the interfaces
    /// that a class below adds.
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
        public abstract class Both : First(), Q, K { abstract override func F(): String; override func K.F(): Any = "Both" }
        """,
        """
        class D : C() { override func F(): String = "D" }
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
        D B D D
        E B E
        G Both G
        H H H

        """);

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
            func Main() { }
            """,
            TestReferences.WithLibrary);
        AssertDiagnostics(
            library.Options,
            """
            open class C : A(), ISettlesRank { override let Rank: Int = 1 }
            class D : C(), ISettlesRank
            class E : A(), ISettlesRank { override let Rank: Int = 1; override func INeedsRank.get_Rank(): Int = 2 }
            class F : A(), IHiddenRank { override let Rank: Int = 1 }
            class G : B(), IRankExtras { override func get_Item(index: Int): Int = 1 }
            class H : A(), ISettlesRank, IHiddenRank { override let Rank: Int = 1 }
            class I : A(), ISettlesRank, ISettlesRankToo { override let Rank: Int = 1 }
            class J : Level(), ISettlesLevel { override func get_Level(): Int = 1; override func set_Level(value: Int) { } }
            class M : Count(), ISettlesRank { override func get_Rank(): Int = 1 }
            class N : Count(), ISettlesRank, IHiddenRank { override func get_Rank(): Int = 1 }
            func Main() { }
            """,
            "SILK2330 1:49: The getter of 'C.Rank' cannot implement the method 'INeedsRank.get_Rank'; implement it explicitly, as 'override func INeedsRank.get_Rank'",
            "SILK2226 4:16: 'F' cannot implement 'IHiddenRank.get_Rank' because it is not accessible",
            "SILK2226 5:16: 'G' cannot implement 'IRankExtras.subscript' because Silk cannot declare indexers yet",
            "SILK2226 6:30: 'H' cannot implement 'IHiddenRank.get_Rank' because it is not accessible",
            "SILK2330 6:57: The getter of 'H.Rank' cannot implement the method 'INeedsRank.get_Rank'; implement it explicitly, as 'override func INeedsRank.get_Rank'",
            "SILK2267 7:30: 'I' inherits 'get_Rank' from both 'ISettlesRank' and 'ISettlesRankToo'; override it to choose one",
            "SILK2330 8:50: The method 'J.get_Level' cannot implement the getter of 'INeedsLevel.Level'; implement the property explicitly, as 'override var INeedsLevel.Level'");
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
            class F : A(), ISettlesLabel { override let Label: Any = "F" }
            class G : N(), ISettlesCaption
            class H : N(), ISettlesCaption { override func get_Caption(): String = "H" }
            func Main() { }
            """,
            "SILK2330 1:16: The getter of 'A.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 2:16: The getter of 'A.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 3:17: The getter of 'A.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 5:45: The getter of 'F.Label' cannot implement the method 'INeedsLabel.get_Label'; implement it explicitly, as 'override func INeedsLabel.get_Label'",
            "SILK2330 6:16: The method 'M.get_Caption' cannot implement the getter of 'IHasCaption.Caption'; implement the property explicitly, as 'override let IHasCaption.Caption'",
            "SILK2330 7:16: The method 'M.get_Caption' cannot implement the getter of 'IHasCaption.Caption'; implement the property explicitly, as 'override let IHasCaption.Caption'");
        await AssertRunsAsync(
            """
            class C : B(), ISettlesLabel { override func INeedsLabel.get_Label(): Any = "C" }
            func Main() { Print("${(C() as Labelled).Label} ${(C() as INeedsLabel).get_Label()}") }
            """,
            "B C\n",
            library.Options);
    }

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
        func Use(b: Base) { Print("${b.G()} ${b.P()}") }
        func Main() { Use(C()) }
        """,
        """
        7 c c c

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
    /// The override counts as declared by the library's class, so a call takes an overload of its own class first.
    /// </summary>
    [Theory]
    [InlineData("func F(x: Any)")]
    [InlineData("protected func F(x: Any)")]
    [InlineData("func F(x: Any, y: Int = 2)")]
    public Task OverrideForAHiddenInterface_ComesAfterOverloadsOfItsClass(string overload) => AssertRunsWithLibraryAsync(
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
        "cDDA D DDDA D DDDA DDA\n");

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
            public abstract class B : A(), J { abstract override func F(): String; override func H() = 1 }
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
        public interface HasDefault : I { override func F(): Int = 1 }
        public interface Settable { var P: Int }
        internal interface Secret { func S(): Int }
        public abstract class A : I
        public abstract class B : A(), Secret { override func F(): Int = 1 }
        public abstract class Both : I, Settable { abstract override var P: Int }
        """;

    /// <summary>
    /// The members are abstract ones of the class, so only an <c>override</c> implements them.
    /// </summary>
    [Theory]
    [InlineData("class C : A()", "SILK2198 1:7: 'C' does not implement 'A.P: Int' and 'A.F(): Int'")]
    [InlineData("class C : B()", "SILK2198 1:7: 'C' does not implement 'B.S(): Int' and 'A.P: Int'")]
    [InlineData("class C : A(), I", "SILK2198 1:7: 'C' does not implement 'A.P: Int' and 'A.F(): Int'")]
    [InlineData("class C : A() { override let P = 2 }", "SILK2198 1:7: 'C' does not implement 'A.F(): Int'")]
    [InlineData("class C : A(), HasDefault { override let P = 2 }", "SILK2198 1:7: 'C' does not implement 'A.F(): Int'")]
    [InlineData("class C : A(), I { override func I.F() = 1; override let P = 2 }", "SILK2198 1:7: 'C' does not implement 'A.F(): Int'")]
    [InlineData("class C : Both(), I { override func F() = 1; override let I.P = 2 }", "SILK2198 1:7: 'C' does not implement 'Both.P: Int'")]
    [InlineData("class C : A() { func F() = 1; override let P = 2 }", "SILK2122 1:22: 'F' must be marked 'override' because it overrides 'A.F'")]
    [InlineData("class C : A() { override func F() = \"\"; override let P = 2 }",
        "SILK2126 1:31: 'F' returns 'String', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("class C : A() { override func F(x: Int) = 1; override let P = 2 }", "SILK2125 1:31: 'F(Int)' overrides nothing; 'A' declares 'F()'")]
    [InlineData("class C : A() { override func F() = super.F(); override let P = 2 }", "SILK2234 1:43: Cannot call 'A.F' with 'super' because it is abstract")]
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

    /// <summary>
    /// A member like one that the library implements explicitly is unrelated to it, also if the class implements
    /// another member of the interface.
    /// </summary>
    [Fact]
    public Task MemberLikeAKeptOne_IsUnrelated()
        => AssertRunsWithLibraryAsync(
            """
            public interface X
            public interface Y
            public class XY : X, Y
            public interface I { func F(): Int; func H(): X }
            public interface K { func H(): Y }
            public abstract class A : I, K { override func I.F() = 1; abstract override func H(): XY }
            public interface J { let P: Int; let Q: X }
            public interface L { let Q: Y }
            public abstract class B : J, L { override let J.P = 1; abstract override let Q: XY }
            """,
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
    /// The class has no member of its own for one of a hidden interface if a subclass could not name a type in the signature. No class of
    /// another assembly can then implement it.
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
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            """
            class C : A() { override func G(): Int = 1 }
            func Main() { }
            """,
            "SILK2198 1:7: 'C' does not implement 'Hidden.F(): Secret'");
    }

    /// <summary>That is the same for a member that the class of the library can't declare.</summary>
    [Fact]
    public void ClassBelowAnotherLanguage_ListsTheInterfaceForAMemberThatNoClassDeclares()
    {
        using var first = new SilkLibrary(
            "First", "public interface I { func F(): Any; func H(): Any = 1 }; public open class X { protected open func F(): Any = 1 }; public abstract class A : X(), I; func Main() { }");
        using var second = SilkLibrary.OfAnotherLanguage("Second", "public abstract class N : A(); func Main() { }", first.Options);
        AssertDiagnostics(second.Options, "class C : N() { override func I.F(): Any = 1 }; func Main() { }", "SILK2311 1:31: 'C' does not list 'I', so it cannot implement 'I.F'");
        AssertDiagnostics(second.Options, "abstract class B : N() { func T() = H() }; class D : B(), I { override func I.F(): Any = 1 }; func Main() { }", "SILK2002 1:37: The function 'H' does not exist");
    }

    /// <summary>As in C#, a class below one of another language has the defaults of an interface only if it lists that itself.</summary>
    [Fact]
    public async Task ClassBelowAnotherLanguage_ListsTheInterfaceForItsDefaults()
    {
        using var first = new SilkLibrary("First", "public interface I { func F(): Any; func H(): Any = \"h\" }; public abstract class A : I; func Main() { }");
        using var second = SilkLibrary.OfAnotherLanguage("Second", "public abstract class N : A(); func Main() { }", first.Options);
        AssertDiagnostics(second.Options, "class C : N() { override func F(): Any = 1; func G() = H() }; func Main() { }", "SILK2002 1:56: The function 'H' does not exist");
        AssertDiagnostics(second.Options, "class C : N() { override func F(): Any = 1; override func H(): Any = 2 }; func Main() { }", "SILK2311 1:59: 'C' does not list 'I', so it cannot implement 'I.H'");
        await AssertRunsAsync(
            """
            class C : N() { override func F(): Any = "c"; func H(): Any = "own" }
            class D : N(), I { override func F(): Any = "d"; func G() = H() }
            func Main() { Print("${C().H()} ${(C() as I).H()} ${(C() as I).F()} ${D().G()}") }
            """,
            "own h c h\n",
            second.Options);
    }

    /// <summary>
    /// A class in another language that overrides the members with ones that can return null implements no interface that rules it out.
    /// </summary>
    [Fact]
    public void OverrideInAnotherLanguageThatMayReturnNull_DoesNotFitAStricterInterface()
    {
        const string Interface = "public interface I { func F(): String?; let P: String? }\nfunc Main() { }\n";
        using var first = new SilkLibrary("First", $"{Interface}public abstract class A : I");
        // Like C#, the compiler overrides nothing else here than the members of the class.
        using var withoutInterface = new SilkLibrary("First", $$"""{{Interface}}public abstract class A { abstract func F(): String?; abstract let P: String? }""");
        using var second = SilkLibrary.OfAnotherLanguage(
            "Second", "public open class N : A() { override func F(): String? = null; override let P: String? = null }; func Main() { }", withoutInterface.Options);
        AssertDiagnostics(
            first.Options with { ReferencePaths = [.. first.Options.ReferencePaths, second.Options.ReferencePaths[^1]] },
            "class C : N(), M; interface M : I { override func F(): String; override let P: String }; func Main() { }",
            "SILK2198 1:7: 'C' does not implement 'M.F(): String' and 'M.P: String'");
    }

    /// <summary>
    /// A class in another language extends the abstract one and need not list its interfaces. Like its subclasses, it overrides the
    /// members that the compiler added to the abstract class.
    /// </summary>
    [Fact]
    public async Task ClassOfAnotherLanguageBetween_LeavesOutTheMembersToo()
    {
        using var first = new SilkLibrary(
            "First",
            """
            public interface I { func F(): Any; let P: Any }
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
            class H : Overriding()
            class K : Overriding() { override func H(): String = super.H() + "k" }
            func Main() { Print(C().G()); Print(H().G()); Print(K().G()) }
            """,
            "c p\no\nok\n",
            second.Options);
        AssertDiagnostics(
            second.Options, "class C : Plain(); func Main() { }", "SILK2198 1:7: 'C' does not implement 'A.P: Any' and 'A.F(): Any'");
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
