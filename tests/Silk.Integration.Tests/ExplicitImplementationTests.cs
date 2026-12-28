using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Members that implement one of an interface explicitly: which one a call on the type and one through each interface runs
/// (rule 4.10.6).
/// </summary>
public sealed class ExplicitImplementationTests
{
    /// <summary>
    /// The explicit member runs only through its interface, also from a default member of it, and the plain one on the type.
    /// </summary>
    [Fact]
    public Task Class_RunsTheExplicitMemberThroughItsInterface() => AssertRunsAsync(
        """
        interface A { func F(): String; let P: Int; var Q: Int; func Twice(): String = F() + F() }
        interface B { func F(): Int; let P: String }
        class Outer { interface A { func F(n: Int = 5): Int } }
        class C : A, B, Outer.A {
            override func A.F(): String = "a$Size"
            override func B.F() = 2
            override func Outer.A.F(n: Int): Int = n * 10
            func F(): String = "plain " + (self as A).F()
            override let A.P: Int = 1
            override let B.P = "b"
            let P: Bool = true
            let Size: Int = 7
            override var A.Q: Int = 3
                get() = field * 2
                set(v) { field = v + 1 }
        }
        func Main() {
            let c = C()
            Print("${c.F()} ${(c as A).F()} ${(c as B).F()} ${(c as Outer.A).F()} ${(c as Outer.A).F(2)} ${(c as A).Twice()}")
            Print("${c.P} ${(c as A).P} ${(c as B).P}")
            let a: A = c
            a.Q = 5
            a.Q++
            Print(a.Q)
        }
        """,
        """
        plain a7 a7 2 50 20 a7a7
        true 1 b
        28

        """);

    /// <summary>
    /// In a struct, the member can be <c>mutating</c> and changes the object that the struct was copied into. An explicit
    /// property with a backing field is part of the value of the struct, in the order of the source.
    /// </summary>
    [Fact]
    public Task Struct_ChangesTheObject_AndHasAnExplicitPropertyInItsValue() => AssertRunsAsync(
        """
        interface A { func Step(): Int; let P: Int; var Q: Int; var R: Int; func Twice(): Int { Step(); return Step() } }
        struct S(var N: Int) : A {
            override mutating func A.Step(): Int { N += 1; return N }
            override let A.P: Int = 4
            override var A.Q: Int
                get() = N
                mutating set(v) { N = v }
            override var A.R: Int = 6
            let Last: Int = 9
        }
        func Main() {
            var s = S(1)
            let a: A = s
            a.Step()
            a.Q += 5
            Print("$s $a ${a.P} ${a.Twice()} ${a.R}")
            let same = a as S == S(9)
            a.R = 7
            Print("$same ${a as S == S(9)} ${(a as S).GetHashCode() == S(9).GetHashCode()}")
            Print("${(a as S).Copy(3)}")
        }
        """,
        """
        S(N=1, A.P=4, A.R=6, Last=9) S(N=7, A.P=4, A.R=6, Last=9) 4 9 6
        true false false
        S(N=3, A.P=4, A.R=7, Last=9)

        """);

    /// <summary>
    /// The code that creates an object can use it once every property has its value, the explicit ones included (rule 4.6.3).
    /// Assigning a plain property of the same name is apart from that.
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public Task Construction_UsesTheObject_AfterItsExplicitPropertiesAreAssigned(string kind) => AssertRunsAsync(
        $$"""
        interface A { let P: String; var Q: Int }
        {{kind}} C : A {
            let Start: Int = 2
            override let A.P: String = "p$Start"
            let P: Int
            override var A.Q: Int = Start + 1
                get() = field * 10
                {{(kind == "struct" ? "mutating " : "")}}set(v) { field = v }
            init { P = 1; Print("init ${Show()}") }
            init(more: Int) { Print("more $more ${(self as A).P}") }
            init(): self(4) { Print("delegated ${(self as A).Q}") }
            func Show(): String = "$P ${(self as A).P} ${(self as A).Q}"
        }
        func Main() { Print(C().Show()) }
        """,
        """
        init 1 p2 30
        more 4 p2
        delegated 30
        1 p2 30

        """);

    /// <summary>
    /// An explicit default of an interface takes the place of the member in the types that list the interface, which can still
    /// implement it themselves. A member that a class inherits from its base class comes before every default (rule 4.11).
    /// </summary>
    [Fact]
    public Task Interface_GivesAMemberOfAnotherOneADefault() => AssertRunsAsync(
        """
        interface A { func F(): String; func G(): String = "A.G"; var P: Int }
        interface I : A {
            override func A.F(): String = "I.F"
            override func A.G(): String = "I" + super.G()
            override var A.P: Int
                get() = 5
                set(v) { Print("I.P $v") }
        }
        interface J : I { override func F(): String = "J.F" }
        class Keeps : I
        class Plain : I { override func F(): String = "Plain"; override var P: Int = 6 }
        class Again : I { override func A.F(): String = "Again" }
        class OfJ : J
        open class Base { open func F(): String = "Base" }
        class Inherits : Base(), I
        struct S : I { func Both(): String = (self as A).F() + (self as A).G() }
        func Show(a: A): String { a.P = 7; return "${a.F()} ${a.G()} ${a.P}" }
        func Main() {
            Print(Show(Keeps()))
            Print(Show(Plain()))
            Print(Show(Again()))
            Print("${Show(OfJ())} ${OfJ().F()}")
            Print("${Show(Inherits())} ${Inherits().F()}")
            Print("${Show(S())} ${S().Both()}")
        }
        """,
        """
        I.P 7
        I.F IA.G 5
        Plain IA.G 7
        I.P 7
        Again IA.G 5
        I.P 7
        J.F IA.G 5 J.F
        I.P 7
        Base IA.G 5 Base
        I.P 7
        I.F IA.G 5 I.FIA.G

        """);

    /// <summary>
    /// A subclass inherits the explicit member, whatever members of its own it has, unless it lists the interface again and
    /// implements the member there.
    /// </summary>
    [Fact]
    public Task Subclass_InheritsTheMember_UntilItListsTheInterfaceAgain() => AssertRunsAsync(
        """
        interface A { func F(): String; func G(): String }
        open class C : A { override func A.F(): String = "C explicit"; override func G(): String = "C.G" }
        open class D : C() { override func G(): String = "D.G"; open func F(): String = "D plain" }
        class Lists : D(), A
        class Implements : D(), A { override func F(): String = "again" }
        class Explicit : C(), A { override func A.F(): String = "explicit again"; func F(): String = "plain" }
        class Overrides : D() { override func F(): String = "plain override" }
        func Show(d: C) { Print("${(d as A).F()}, ${(d as A).G()}") }
        func Main() {
            Show(C())
            Show(D())
            Show(Lists())
            Show(Implements())
            Show(Explicit())
            Show(Overrides())
            Print("${D().F()}, ${Lists().F()}, ${Implements().F()}, ${Explicit().F()}, ${(Overrides() as D).F()}")
        }
        """,
        """
        C explicit, C.G
        C explicit, D.G
        C explicit, D.G
        again, D.G
        explicit again, C.G
        C explicit, D.G
        D plain, D plain, again, plain, plain override

        """);

    /// <summary>
    /// A class that implements another member of the interface has a row for it in .NET, which would then take a public method
    /// of the class for the one that a base class or an interface implements explicitly.
    /// </summary>
    [Theory]
    [InlineData("abstract class Base : A { override func A.F(n: Int): String = \"explicit $n\"; override var A.P: Int = 4 }")]
    [InlineData("""
        interface I : A { override func A.F(n: Int): String = "explicit $n"
            override var A.P: Int
                get() = 5
                set(v) { } }
        abstract class Base : I
        """)]
    public Task PublicMemberLikeAnExplicitOne_DoesNotReplaceIt(string declarations) => AssertRunsAsync(
        $$"""
        interface A { func F(n: Int): String; func G(): Any; var P: Int }
        {{declarations}}
        open class Sub : Base() {
            override func G(): Any = "G"
            open func F(n: Int): String = "plain"
            open var P: Int = 10
        }
        class SubSub : Sub() { override func G(): String = "SubSub"; override func F(n: Int): String = "override"; override var P: Int = 11 }
        func Show(s: Sub) {
            let a: A = s
            a.P += 1
            Print("${a.F(1)} ${a.G()} ${a.P == 5} ${s.F(1)} ${s.P}")
        }
        func Main() {
            Show(Sub())
            Show(SubSub())
        }
        """,
        """
        explicit 1 G true plain 10
        explicit 1 SubSub true override 11

        """);

    /// <summary>
    /// It settles what no one member can implement: other return types, types that differ by boxing, a method and a property of
    /// one name, and two defaults. The other one can be implemented by a plain member, an inherited one too.
    /// </summary>
    [Fact]
    public Task ConflictOfTwoInterfaces_IsSettled() => AssertRunsAsync(
        """
        interface A { func F(): Int; func X(): Int; func D(): String = "A.D" }
        interface B { func F(): String; var X: Int; func D(): String = "B.D" }
        interface V { func F(): Any }
        class Declares : A, B {
            override func A.F(): Int = 1
            override func F(): String = "s"
            override func A.X(): Int = 2
            override var X: Int = 3
            override func A.D(): String = super<A>.D() + "!"
        }
        open class Has { func F(): String = "inherited"; var X: Int = 4; func D(): String = "Has.D" }
        class Inherits : Has(), A, B { override func A.F(): Int = 5; override func A.X(): Int = 6 }
        open class All : A, B, V {
            override func A.F(): Int = 1
            override func B.F(): String = "x"
            override func V.F(): Any = 5
            override func A.X(): Int = 2
            override var B.X: Int = 3
            override func A.D(): String = "a"
            override func B.D(): String = "b"
        }
        class Sub : All(), B, A { override func F(): String = "Sub"; override var X: Int = 11; override func D(): String = "Sub.D" }
        func Show(a: A, b: B) { Print("${a.F()} ${b.F()} ${a.X()} ${b.X} ${a.D()} ${b.D()}") }
        func Main() {
            let one = Declares()
            Show(one, one)
            Print("${one.F()} ${one.X} ${one.D()}")
            let two = Inherits()
            Show(two, two)
            let three = All()
            Show(three, three)
            let four = Sub()
            Show(four, four)
            Print("${(three as V).F()} ${(four as V).F()} ${four.F()} ${four.X}")
        }
        """,
        """
        1 s 2 3 A.D! B.D
        s 3 B.D
        5 inherited 6 4 Has.D Has.D
        1 x 2 3 a b
        1 Sub 2 11 Sub.D Sub.D
        5 5 Sub 11

        """);

    /// <summary>
    /// A class that lists the interface again cannot implement the member with an override whose type does not fit. The one of
    /// the base class still runs, also when the type is inferred but the overridden member shows that it cannot fit, or when
    /// only the setter is missing or is less visible, or when it fits only one of the members that share an implementation.
    /// </summary>
    [Fact]
    public Task OverrideThatDoesNotFitTheInterfaceListedAgain_LeavesTheExplicitMember() => AssertRunsAsync(
        """
        interface A { func F(): Int; func G(): Int; var P: Int; var Q: Int }
        interface More : A
        open class C : A {
            override func A.F(): Int = 1
            open func F(): String = "C"
            override func A.G(): Int = 2
            open func G(): String = "C.G"
            override var A.P: Int = 3
            open let P: Int = 4
            override var A.Q: Int = 6
            open var Q: Int = 7
                protected set
        }
        class D : C(), More { override func F(): String = "D"; override func G() = "D.G"; override let P: Int = 5; override var Q: Int = 8 }
        interface Root { func F(): Any }
        interface Narrow : Root { override func F(): String }
        open class E : Narrow { override func Narrow.F(): String = "E"; open func F(): Any = "open" }
        class FitsOnlyTheRoot : E(), Narrow { override func F(): Any = "root" }
        func Main() {
            let d = D()
            let a: A = d
            a.P += 10
            let e = FitsOnlyTheRoot()
            Print("${(e as Root).F()} ${(e as Narrow).F()} ${e.F()}")
            Print("${a.F()} ${a.G()} ${a.P} ${a.Q} ${d.F()} ${d.G()} ${d.P} ${d.Q}")
        }
        """,
        "E E root\n1 2 13 6 D D.G 5 8\n");

    /// <summary>
    /// The interface members that override one another have one implementation in .NET, whichever of them is named.
    /// </summary>
    [Fact]
    public Task MembersThatOverrideOneAnother_AreImplementedTogether() => AssertRunsAsync(
        """
        interface Z { func F(): Any; let P: Any }
        interface Y { func F(): Any; let P: Any }
        interface A : Z { override func F(): String; override let P: String }
        interface B : Z { override func F(): String = "B"; override let P: String }
        interface W : Z, Y { override func F(): String; override let P: String }
        interface V : W { override func W.F(): String = "V"; override var Y.P: String
            get() = "V.P" }
        class C : A, B { override func A.F() = "C"; override let A.P = "C.P" }
        class D : A { override func Z.F(): String = "D"; override let Z.P: String = "D.P" }
        class E : W { override func Y.F(): String = "E"; override let Y.P: String = "E.P" }
        class H : V
        func Show(z: Z) { Print("${z.F()} ${z.P}") }
        func Main() {
            let c = C(); let d = D(); let e = E(); let h = H()
            Show(c); Show(d); Show(e); Show(h)
            Print("${(c as A).F()} ${(c as B).F()} ${(c as B).P.Length} ${(d as A).F()} ${(d as A).P}")
            Print("${(e as W).F()} ${(e as Y).F()} ${(e as Y).P} ${(h as W).F()} ${(h as Y).F()} ${(h as W).P}")
        }
        """,
        """
        C C.P
        D D.P
        E E.P
        V V.P
        C C 3 D D.P
        E E E.P V V V.P

        """);

    /// <summary>
    /// Two objects with explicit members of the same interface keep them apart, and an explicit member can use everything that
    /// the type has, a <c>private</c> member too.
    /// </summary>
    [Fact]
    public Task ExplicitMember_IsCodeOfTheType() => AssertRunsAsync(
        """
        interface Comparer { func Compare(other: Comparer): Int; let Rank: Int }
        class Card(private let Value: Int) : Comparer {
            private var Uses: Int = 0
            override var Comparer.Rank: Int
                get() { Uses++; return Value * 10 + Uses }
            override func Comparer.Compare(other: Comparer): Int = (self as Comparer).Rank - other.Rank
        }
        func Main() {
            let one: Comparer = Card(5)
            let two: Comparer = Card(3)
            Print("${one.Compare(two)} ${one.Rank} ${two.Rank}")
        }
        """,
        "20 52 32\n");

    /// <summary>
    /// If the base class is <c>abstract</c>, .NET looks in the subclass for each member that only an interface implements, although
    /// the subclass does not list the interface.
    /// </summary>
    [Fact]
    public Task PublicMemberBelowAnAbstractClass_DoesNotReplaceAnExplicitDefault() => AssertRunsAsync(
        """
        interface A { func F(): String; let P: String; func G(): String }
        interface X { func F(): String }
        interface I : A {
            override func A.F(): String = "I"
            override var A.P: String get() = "I.P"
            override func A.G(): String = "I.G"
        }
        abstract class Base : I
        open class Sub : Base() { open func F(): String = "Sub"; open let P: String = "Sub.P" }
        class ForX : Base(), X { override func F(): String = "ForX" }
        abstract class Between : Base()
        abstract class Declares : Between() { open func F(): String = "Declares" }
        class Last : Declares()
        class Lists : Declares(), A
        open class Whole : I
        abstract class Partial : Whole() { open func F(): String = "Partial" }
        class BelowPartial : Partial()
        func Show(a: A) { Print("${a.F()} ${a.P} ${a.G()}") }
        func Main() {
            Show(Sub()); Show(ForX()); Show(Last()); Show(Lists()); Show(BelowPartial())
            Print("${Sub().F()} ${(ForX() as X).F()} ${Last().F()} ${BelowPartial().F()}")
        }
        """,
        """
        I I.P I.G
        I I.P I.G
        I I.P I.G
        I I.P I.G
        I I.P I.G
        Sub ForX Declares Partial

        """);

    /// <summary>
    /// The interface members that .NET cannot implement apart from one another get another implementation together, also where
    /// only the subclass lists the interface that joins them.
    /// </summary>
    [Fact]
    public Task MembersThatOverrideOneAnother_AreImplementedAgainTogether() => AssertRunsAsync(
        """
        interface A { func F(): String }
        interface B { func F(): String }
        interface Both : A, B { override func F(): String; }
        interface Narrow : A { override func F(): String }
        open class C : Both { override func Both.F(): String = "C" }
        class Plain : C(), B { override func F(): String = "Plain" }
        class Explicit : C(), B { override func B.F(): String = "Explicit" }
        open class OfA : A { override func A.F(): String = "OfA" }
        class Joins : OfA(), Both
        class Narrows : OfA(), Narrow
        class Unrelated : OfA(), Narrow { func F(): Int = 3 }
        open class Each : A, B { override func A.F(): String = "a"; override func B.F(): String = "b" }
        class JoinsAgain : Each(), Both { override func Both.F(): String = "both" }
        func Show(both: Both) { Print("${both.F()} ${(both as A).F()} ${(both as B).F()}") }
        func Main() {
            Show(C()); Show(Plain()); Show(Explicit()); Show(Joins()); Show(JoinsAgain())
            Print("${(Narrows() as Narrow).F()} ${(Narrows() as A).F()} ${(Unrelated() as Narrow).F()} ${Unrelated().F()}")
        }
        """,
        """
        C C C
        Plain Plain Plain
        Explicit Explicit Explicit
        OfA OfA OfA
        both both both
        OfA OfA OfA 3

        """);

    /// <summary>
    /// Where base classes implement members apart that a subclass joins, one member of the subclass runs for all of them. If
    /// the subclass is <c>abstract</c>, it may leave that to its own subclasses, which then list the interface again.
    /// </summary>
    [Fact]
    public Task MembersThatBaseClassesImplementApart_GetOneImplementationWhereTheyAreJoined() => AssertRunsAsync(
        """
        interface A { func F(): String; let P: Int }
        interface B { func F(): String = "B"; let P: Int }
        interface J : A, B { override func F(): String; override let P: Int }
        open class C : A { override func A.F() = "C"; override let A.P = 1 }
        open class Plain : C(), B { override func F() = "Plain"; override let P = 2 }
        open class Explicit : C(), B { override func B.F() = "Explicit"; override let B.P = 3 }
        open class Both : A, B { override func A.F() = "a"; override let A.P = 4; override func F() = "b"; override let P = 5 }
        class D1 : Plain(), J { override func J.F() = "D1"; override let J.P = 11 }
        class D2 : Explicit(), J { override func F() = "D2"; override let P = 12 }
        abstract class L1 : Plain(), J
        class D3 : L1(), J { override func F() = "D3"; override let P = 13 }
        abstract class L2 : Explicit(), J { func Use() = "uses ${(self as J).F()} ${(self as B).P}" }
        class D4 : L2(), J { override func F() = "D4"; override let P = 14 }
        abstract class L3 : Both(), J
        class D5 : L3(), J { override func F() = "D5"; override let P = 15 }
        class D6 : L1(), A { override func A.F() = "D6"; override let A.P = 16 }
        open class Replaced : A { override func F() = "Replaced"; override let P = 6 }
        open class Replaces : Replaced(), B { override func F() = "Replaces"; override let P = 17 }
        class D7 : Replaces(), J
        class D8 : C(), J
        open class Named : A { override func A.F() = "Named"; override let A.P = 7; open func F() = "own"; open let P = 8 }
        open class Inherits : Named(), B
        abstract class L4 : Inherits(), J
        class D9 : L4(), J { override func F() = "D9"; override let P = 18 }
        interface Default : A { override func F() = "Default"; override var P: Int get() = 9 }
        open class OfDefault : Default, B { override func A.F() = "a"; override let A.P = 4; override func B.F() = "b"; override let B.P = 5 }
        abstract class L5 : OfDefault(), J
        class D10 : L5(), J { override func F() = "D10"; override let P = 19 }
        open class Other : A { override func A.F() = "A"; override let A.P = 7; open func F() = 5; open let P = "other" }
        open class OtherToo : Other(), B { override func B.F() = "B"; override let B.P = 8 }
        abstract class L6 : OtherToo(), J { override func F(): Int = 6; override let P: String = "L6" }
        class D11 : L6(), J { override func J.F() = "D11"; override let J.P = 20 }
        abstract class L7 : Other(), J
        class D12 : L7() { override func F() = 7; override let P = "D12" }
        func Show(j: J) { Print("${j.F()} ${(j as A).F()} ${(j as B).F()} ${j.P} ${(j as A).P} ${(j as B).P}") }
        func Main() {
            Show(D1()); Show(D2()); Show(D3()); Show(D4()); Show(D5()); Show(D6()); Show(D7()); Show(D8()); Show(D9()); Show(D10()); Show(D11()); Show(D12())
            Print("${D4().Use()} ${D6().F()} ${D6().P}")
            Print("${D11().F()} ${D11().P} ${D12().F()} ${D12().P}")
        }
        """,
        """
        D1 D1 D1 11 11 11
        D2 D2 D2 12 12 12
        D3 D3 D3 13 13 13
        D4 D4 D4 14 14 14
        D5 D5 D5 15 15 15
        D6 D6 D6 16 16 16
        Replaces Replaces Replaces 17 17 17
        C C C 1 1 1
        D9 D9 D9 18 18 18
        D10 D10 D10 19 19 19
        D11 D11 D11 20 20 20
        A A A 7 7 7
        uses D4 14 Plain 2
        6 L6 7 D12

        """);

    /// <summary>
    /// An <c>abstract</c> class gets no bridge to an implementation whose type does not fit the member that it leaves out.
    /// </summary>
    [Theory]
    [InlineData("open class C2 : C(), Y { override func F(): String = \"C2\"; override let P: String = \"C2\" }")]
    [InlineData("open class C2 : C(), Y { override func Y.F() = \"C2\"; override let Y.P = \"C2\" }")]
    [InlineData("open class C2 : X, Y { override func X.F() = 5; override let X.P = 5; override func F(): String = \"C2\"; override let P: String = \"C2\" }")]
    [InlineData("open class C2 : C()")]
    public Task AbstractClassThatLeavesOutAMoreSpecificMember_HasNoBridgeForIt(string classes) => AssertRunsAsync(
        $$"""
        interface X { func F(): Any; let P: Any }
        interface Y { func F(): String; let P: String }
        interface Z : X, Y { override func F(): String; override let P: String }
        open class C : X { override func X.F() = 5; override let X.P = 5 }
        {{classes}}
        abstract class Leaves : C2(), Z
        class E : Leaves(), Z { override func F(): String = "E"; override let P: String = "P" }
        func Main() {
            let z: Z = E()
            Print("${z.F()} ${(z as X).F()} ${(z as Y).F()} ${z.P} ${(z as X).P} ${(z as Y).P}")
        }
        """,
        "E E E P P P\n");

    /// <summary>
    /// An unrelated member, one without the setter that the interface needs, and one that does not fit a default whose type is
    /// inferred leave the joined members as they are, through several overrides of it.
    /// </summary>
    [Fact]
    public Task UnrelatedMembersOfBaseClasses_LeaveTheJoinedMembersAsTheyAre() => AssertRunsAsync(
        """
        interface A { func F(): String }
        interface B { func F(): String }
        interface J : A, B { override func F(): String }
        interface PA { var P: String }
        interface PB { let P: String }
        interface PJ : PA, PB { override var P: String }
        interface Default : A { override func F() = "Default" }
        open class U : A { override func A.F() = "U"; open func F() = 5 }
        open class U2 : U(), B { override func B.F() = "U2" }
        abstract class Leaves : U2(), J
        abstract class Overrides : Leaves() { override func F() = 6 }
        abstract class Again : Overrides() { override func F() = 7 }
        class E : Again(), J { override func J.F() = "E" }
        open class V : PA { override var PA.P = "V"; open let P: String = "own" }
        open class V2 : V(), PB
        abstract class LeavesP : V2(), PJ
        abstract class OverridesP : LeavesP() { override let P = "override" }
        class G : OverridesP(), PJ { override var PJ.P = "G" }
        open class K : B { open func F(): Int = 5; override func B.F() = "K" }
        abstract class K2 : K(), Default
        class H : K2(), J
        func Show(j: J) { Print("${j.F()} ${(j as A).F()} ${(j as B).F()}") }
        func Main() {
            Show(E())
            Show(H())
            Print("${E().F()} ${H().F()} ${G().P} ${(G() as PJ).P} ${(G() as PA).P} ${(G() as PB).P}")
        }
        """,
        """
        E E E
        K K K
        7 5 override G G G

        """);

    /// <summary>
    /// The public member of a base class comes before the explicit default of an interface where the subclass joins the two
    /// (rule 4.11), although .NET runs the default for the base class.
    /// </summary>
    [Fact]
    public Task MemberOfABaseClass_RunsInsteadOfAnExplicitDefaultThatASubclassJoinsWithIt() => AssertRunsAsync(
        """
        interface A { func F(): String; let P: Int }
        interface B { func F(): String; let P: Int }
        interface I : A { override func A.F() = "I"; override var A.P: Int get() = 1 }
        interface J : A, B { override func F(): String; override let P: Int }
        abstract class Abstract : I, B
        open class BelowAbstract : Abstract() { override func F() = "C1"; override let P = 2 }
        open class Open : I
        open class BelowOpen : Open(), B { override func F() = "C2"; override let P = 3 }
        class D1 : BelowAbstract(), J
        class D2 : BelowOpen(), J
        func Show(j: J) { Print("${j.F()} ${(j as A).F()} ${(j as B).F()} ${j.P} ${(j as A).P} ${(j as B).P}") }
        func ShowA(a: A) { Print("${a.F()} ${a.P}") }
        func Main() {
            Show(D1())
            Show(D2())
            ShowA(BelowAbstract())
            ShowA(BelowOpen())
        }
        """,
        """
        C1 C1 C1 2 2 2
        C2 C2 C2 3 3 3
        I 1
        I 1

        """);

    /// <summary>
    /// The implementation in .NET has the type of one of the interface members, and the others get its more specific result.
    /// </summary>
    [Fact]
    public Task MembersWithOtherTypes_HaveOneImplementation() => AssertRunsAsync(
        """
        interface X { func N(): String }
        interface Y { func M(): String }
        interface Z : X { }
        class K : Y, Z { override func N() = "n"; override func M() = "m" }
        interface A { func F(): X; let P: Any }
        interface B { func F(): Y; let P: String }
        interface D { func F(): Z }
        interface All : A, B, D { override func F(): K; override let P: String }
        open class C : All { override func A.F(): K = K(); override let A.P: String = "p" }
        class OfB : All { override func B.F(): K = K(); override let B.P = "b" }
        interface Default : All { override func All.F(): K = K(); override var All.P: String get() = "q" }
        class OfDefault : Default
        class Hides : C(), D { func F(): X = K() }
        func Show(all: All) {
            Print("${(all as A).F().N()} ${(all as B).F().M()} ${(all as D).F().N()} ${all.F().M()} ${(all as A).P} ${(all as B).P.Length} ${all.P}")
        }
        func Main() { Show(C()); Show(OfB()); Show(OfDefault()); Show(Hides()) }
        """,
        """
        n m n m p 1 p
        n m n m b 1 b
        n m n m q 1 q
        n m n m p 1 p

        """);

    /// <summary>
    /// The same in a struct, whichever of the members it names, also for one that changes it.
    /// </summary>
    [Fact]
    public Task MembersWithOtherTypes_HaveOneImplementationInAStruct() => AssertRunsAsync(
        """
        interface X { func N(): String }
        class K : X { override func N() = "k" }
        interface A { func F(): Any; func G(): X; let P: Any; func Next(): Any }
        interface B { func F(): String; func G(): K; let P: String; func Next(): String }
        interface J : A, B { override func F(): String; override func G(): K; override let P: String; override func Next(): String }
        struct OfJ(var N: Int) : J {
            override func J.F() = "f$N"
            override func J.G() = K()
            override let J.P = "pp"
            override mutating func J.Next(): String { N += 1; return "n$N" }
        }
        struct OfA(var N: Int) : J {
            override func A.F(): String = "f$N"
            override func A.G(): K = K()
            override var A.P: String get() = "p$N"
            override mutating func A.Next(): String { N += 1; return "n$N" }
        }
        struct OfB(var N: Int) : J {
            override func B.F() = "f$N"
            override func B.G() = K()
            override let B.P = "pp"
            override mutating func B.Next(): String { N += 1; return "n$N" }
        }
        func Show(j: J) {
            let a: A = j
            let b: B = j
            Print("${a.F()} ${b.F().Length} ${j.F()} ${a.G().N()} ${b.G().N()} ${a.P} ${b.P.Length} ${a.Next()} ${b.Next().Length} ${j.Next()}")
        }
        func Main() { Show(OfJ(1)); Show(OfA(2)); Show(OfB(3)) }
        """,
        """
        f1 2 f1 k k pp 2 n2 2 n4
        f2 2 f2 k k p2 2 n3 2 n5
        f3 2 f3 k k pp 2 n4 2 n6

        """);

    /// <summary>
    /// A plain member without a written type implements again what the other members that it overrides or implements allow. One
    /// without <c>override</c> implements nothing again.
    /// </summary>
    [Fact]
    public Task MemberWithAnInferredType_ImplementsWhatItFits() => AssertRunsAsync(
        """
        interface A { func F(): Int; let P: Int }
        interface B { func F(): String = "B"; let P: String }
        interface V { func F(): Any }
        interface I : A { override func A.F(): Int = 7; override var A.P: Int get() = 8 }
        interface N { func Next(n: Int = 5): String }
        open class C : A { override func A.F(): Int = 1; override let A.P: Int = 2 }
        open class OfN : N { override func N.Next(n: Int): String = "OfN" }
        class ForB : C(), A, B { override func F() = "ForB"; override let P = "p" }
        class ForV : C(), A, V { override func F() = "ForV" }
        class ForNone : C(), A { func F() = "ForNone"; let P = "none" }
        class OfI : I { func F() = "OfI"; let P = Text() }
        struct S : I, B { override func F() = "S"; override let P = "s" }
        interface J : I, B { override func F() = "J" }
        class OfJ : J { override let P = "j" }
        class Again : OfN(), N { override func Next(n: Int) = "again $n"; func Twice() = Next() + Next(1) }
        func Text() = Again().Next()
        func Show(a: A) { Print("${a.F()} ${a.P}") }
        func Main() {
            Show(ForB()); Show(ForV()); Show(ForNone()); Show(OfI()); Show(S()); Show(OfJ())
            Print("${(ForB() as B).F()} ${(ForB() as B).P} ${(ForV() as V).F()} ${ForNone().F()} ${ForNone().P} ${OfI().P} ${(S() as B).P}")
            Print("${OfJ().F()} ${(OfJ() as B).F()} ${Again().Twice()}")
        }
        """,
        """
        1 2
        1 2
        1 2
        7 8
        7 8
        7 8
        ForB p ForV ForNone none again 5 s
        J J again 5again 1

        """);

    /// <summary>
    /// An override without a written type joins the members that it overrides from the start, so that an explicit
    /// implementation further down is for all of them.
    /// </summary>
    [Fact]
    public Task OverrideWithAnInferredType_JoinsMembersAtOnce() => AssertRunsAsync(
        """
        interface A { func F(): String }
        interface A2 : A { override func A.F(): String = "A2" }
        interface B { func F(): String }
        interface J : A2, B { override func F() = "J" }
        interface J2 : J { override func A.F(): String = "J2" }
        struct OfJ2 : J2
        abstract class Base : J { abstract override func F(): String }
        class OfBase : Base(), J { override func A.F(): String = "explicit"; override func F(): String = "plain" }
        interface R { func F(): Any }
        interface R1 : R { override func R.F() = 1 }
        interface R2 : R { override func F(): String }
        interface R3 : R1, R2 { override func F() = "R3" }
        class OfR3 : R3
        class Again : R3 { override func R.F(): String = "Again" }
        open class Open : A { override func A.F(): String = "Open"; open func F() = Later() }
        class OfOpen : Open(), A { override func F() = "of ${super.F()}" }
        func Later() = "later"
        func Show(j: J) { Print("${(j as A).F()} ${(j as B).F()} ${j.F()}") }
        func Show(r: R3) { Print("${(r as R).F()} ${(r as R2).F()} ${r.F()}") }
        func Main() { Show(OfJ2()); Show(OfBase()); Show(OfR3()); Show(Again()); Print("${(Open() as A).F()} ${(OfOpen() as A).F()}") }
        """,
        """
        J2 J2 J2
        explicit explicit explicit
        R3 R3 R3
        Again Again Again
        Open of later

        """);

    /// <summary>
    /// An explicit implementation without a written type has the type of the interface member, also where that is inferred, and
    /// its value is converted to it.
    /// </summary>
    [Fact]
    public Task ExplicitMemberWithoutAType_HasTheOneOfTheInterface() => AssertRunsAsync(
        """
        interface A { func F(): Any; func G() = 5; func H(): Long; func U(); let P: Any; let Q: Double }
        class C : A {
            override func A.F() = 1
            override func A.G() = 6
            override func A.H() = 7
            override func A.U() = Print("C")
            override let A.P = "p"
            override let A.Q = 1.5
        }
        struct S(let N: Int) : A {
            override func A.F() = self
            override func A.G() = N
            override func A.H() = G()
            override func A.U() { Print("S") }
            override let A.P = 2
            override let A.Q = 2.5
            func G() = 8
        }
        func Show(a: A) { a.U(); Print("${a.F()} ${a.G()} ${a.H()} ${a.P} ${a.Q}") }
        func Main() { Show(C()); Show(S(3)) }
        """,
        """
        C
        1 6 7 p 1.5
        S
        S(N=3, A.P=2, A.Q=2.5) 3 8 2 2.5

        """);

    /// <summary>
    /// Among overloads, a call on the type or on <c>super</c> leaves out a method that is implemented explicitly, except one that
    /// the type implements itself, on <c>super</c>. A call on the interface ranks them as always (rule 4.17.6).
    /// </summary>
    [Fact]
    public Task OverloadThatIsImplementedExplicitly_RanksOnlyOnItsInterface() => AssertRunsAsync(
        """
        interface Shape { func Scale(by: Int): String = "Shape" }
        interface Solid : Shape { func Scale(by: Long): String = "Solid" }
        class OfShape : Solid {
            override func Shape.Scale(by: Int): String = "OfShape"
            func Calls() = "${Scale(2)} ${super.Scale(2)} ${super<Solid>.Scale(2)}"
        }
        class OfSolid : Solid {
            override func Solid.Scale(by: Long): String = "OfSolid"
            func Calls() = "${Scale(2)} ${super.Scale(2)} ${super<Solid>.Scale(2)}"
        }
        interface Default : Solid { override func Solid.Scale(by: Long): String = "Default" }
        struct OfDefault : Default { func Calls() = "${Scale(2)} ${super.Scale(2)} ${super<Default>.Scale(2)}" }
        func Show(solid: Solid) { Print("${solid.Scale(2)} ${(solid as Shape).Scale(2)}") }
        func Main() {
            Show(OfShape()); Show(OfSolid()); Show(OfDefault())
            Print("${OfShape().Calls()}, ${OfSolid().Calls()}, ${OfDefault().Calls()}")
            let default: Default = OfDefault()
            Print("${OfSolid().Scale(2)} ${default.Scale(2)}")
        }
        """,
        """
        Solid OfShape
        OfSolid Shape
        Default Shape
        Solid Solid Solid, Shape Solid Solid, Shape Shape Shape
        Shape Shape

        """);

    /// <summary>
    /// C# code runs the explicit member of a .NET interface, with another member of the name beside it and without one. A member
    /// without a written type has the type of the interface member.
    /// </summary>
    [Fact]
    public Task MembersOfDotNetInterfaces_RunFromCSharp() => AssertRunsAsync(
        """
        import System
        class Stream : IDisposable {
            override func IDisposable.Dispose() { Print("closed") }
            func Dispose(n: Int) { Print("disposed $n") }
        }
        class Quiet : IDisposable { override func System.IDisposable.Dispose() { Print("quiet") } }
        struct Value(var N: Int) : IDisposable, ICloneable {
            override mutating func IDisposable.Dispose() { N += 1; Print(N) }
            override func ICloneable.Clone(): String = "copy"
            func Clone(): Value = self
        }
        class Gauge : IGauge {
            override let IGauge.Level: Int = 4
            override var IGauge.Unit: String = "m"
            override func IGauge.Raise(by: Int, note: String): Int = by
            let Level: String = "own"
        }
        class Short : IGauge, ICloneable {
            override let IGauge.Level = 7
            override var IGauge.Unit = "k"
            override func IGauge.Raise(by: Int, note: String) = by + 1
            override func ICloneable.Clone() = 8
        }
        func Main() {
            let stream = Stream()
            stream.Dispose(3)
            Clients.Use(stream)
            (stream as IDisposable).Dispose()
            Clients.Use(Quiet())
            Clients.Use(Value(1))
            Print("${Clients.Copy(Value(1))} ${Value(1).Clone().N}")
            Print("${Clients.Read(Gauge())} ${Gauge().Level} ${(Gauge() as IGauge).Raise()}")
            Print("${Clients.Read(Short())} ${Clients.Copy(Short())}")
        }
        """,
        """
        disposed 3
        using
        closed
        closed
        using
        quiet
        using
        2
        copy 1
        4 ms 5 1 own 5
        7 ks 6 2 8

        """,
        WithLibrary);

    /// <summary>
    /// An explicit default for a .NET interface comes before the body in that interface, and after what a .NET base class has
    /// for the member, also if no program can name that.
    /// </summary>
    [Fact]
    public Task ExplicitMemberOfADotNetInterface_ComesAfterTheOnesOfADotNetBaseClass() => AssertRunsAsync(
        """
        import System
        interface Named : IGreeter { override var IGreeter.Greeting: String get() = "Named, $Target" }
        interface Lazy : IWorker { override func IWorker.Work(hours: Int): String = "lazy $hours" }
        class Own : Named { override let Target: String = "own" }
        class OfHermit : Hermit(), Named
        class OfGrump : Grump(), Named
        class OfBold : Bold(), Named
        class Both : ILoudGreeter, Named { override let Target: String = "both"; override let IGreeter.Greeting: String = "Both" }
        class OfWorker : Worker(), Lazy
        class Idle : Lazy { func Work(hours: Int): Int = hours }
        abstract class Resting : Lazy
        open class Sleeping : Resting() { open func Work(hours: Int): String = "sleeping $hours" }
        open class Again : Worker(), IWorker { override func IWorker.Work(hours: Int): String = "again $hours" }
        class Inherits : Again(), IWorker
        open class Fresh : OpenWorker(), IWorker { override func IWorker.Work(hours: Int): String = "fresh $hours" }
        class Plain : Fresh(), IWorker { override func Work(hours: Int): String = "plain $hours" }
        open class Copier : LooseCopier(), ICloneable { override func ICloneable.Clone(): Any = "explicit" }
        class Overrides : Copier() { override func Clone(): String = "override" }
        interface Kept : IDisposable { override func IDisposable.Dispose() { Print("not used") } }
        class Keeps : Hermit(), Kept
        interface Settled : ILoudGreeter, IQuietGreeter { override var IGreeter.Greeting: String get() = "Settled" }
        class Settles : Settled { override let Target: String = "" }
        func Work(worker: IWorker) { Print(worker.Work(1)) }
        func Main() {
            Print(Clients.Greet(Own()))
            Print(Clients.Greet(OfHermit()))
            Print(Clients.Greet(OfGrump()))
            Print(Clients.Greet(OfBold()))
            Print(Clients.Greet(Both()))
            Work(OfWorker()); Work(Idle()); Work(Sleeping()); Work(Again()); Work(Inherits()); Work(Plain())
            Print("${Again().Work(1)} ${Clients.Copy(Copier())} ${Clients.Copy(Overrides())} ${Overrides().Clone()}")
            (Keeps() as IDisposable).Dispose()
            Print(Clients.Greet(Settles()))
        }
        """,
        """
        Named, own Named, own!Named, own!
        Named, hermit Named, hermit!Named, hermit!
        Grr Grr!Grr!
        Bold Bold!Bold!
        Both Both!Both!
        explicit 1
        lazy 1
        lazy 1
        again 1
        again 1
        plain 1
        public 1 explicit explicit override
        hermit disposed
        Settled Settled!Settled!

        """,
        WithLibrary);

    /// <summary>
    /// An explicit implementation is for all the members that share it, also if the .NET base class implements one of them, in
    /// whatever order an interface joins them and whichever of them the declaration names.
    /// </summary>
    [Fact]
    public Task ExplicitMemberThatJoinsInterfaces_ReplacesTheOneOfADotNetBaseClass() => AssertRunsAsync(
        """
        import System
        interface Closer { func Dispose() }
        interface CloserFirst : Closer, IDisposable { override func Dispose() }
        interface CloserLast : IDisposable, Closer { override func Dispose() }
        class First : Hermit(), CloserFirst { override func CloserFirst.Dispose() { Print("first") } }
        class FirstRoot : Hermit(), CloserFirst { override func Closer.Dispose() { Print("first root") } }
        class Last : Hermit(), CloserLast { override func CloserLast.Dispose() { Print("last") } }
        open class LastRoot : Hermit(), CloserLast { override func Closer.Dispose() { Print("last root") } }
        class Inherits : LastRoot(), IDisposable
        class Again : LastRoot(), CloserFirst { override func CloserFirst.Dispose() { Print("again") } }

        interface Job { func Work(hours: Int): String }
        interface JobFirst : Job, IWorker { override func Work(hours: Int): String }
        interface JobLast : IWorker, Job { override func Work(hours: Int): String }
        class Hidden : Worker(), JobFirst { override func JobFirst.Work(hours: Int): String = "hidden $hours" }
        class Open : OpenWorker(), JobLast { override func Job.Work(hours: Int): String = "open $hours" }

        interface Greets { let Greeting: String }
        interface GreetsFirst : Greets, IGreeter { override let Greeting: String }
        interface GreetsLast : IGreeter, Greets { override let Greeting: String }
        class OfGrump : Grump(), GreetsFirst { override let IGreeter.Greeting: String = "grump" }
        class OfGeneric : Sleeper(), GreetsFirst { override let GreetsFirst.Greeting: String = "generic" }
        class OfGenericRoot : Sleeper(), GreetsLast { override let Greets.Greeting: String = "generic root" }
        class OfOverride : Hero(), GreetsFirst { override let GreetsFirst.Greeting: String = "override" }

        func Close(value: IDisposable) { Clients.Use(value); (value as Closer).Dispose() }
        func Work(value: IWorker) { Print("${value.Work(1)}, ${(value as Job).Work(2)}") }
        func Greet(value: IGreeter) { Print("${value.Greeting}, ${(value as Greets).Greeting}") }
        func Main() {
            Close(First()); Close(FirstRoot()); Close(Last()); Close(LastRoot()); Close(Inherits()); Close(Again())
            Work(Hidden()); Work(Open())
            Print("${Hidden().Work(3)}, ${Open().Work(3)}")
            Greet(OfGrump()); Greet(OfGeneric()); Greet(OfGenericRoot()); Greet(OfOverride())
            Print(OfOverride().Greeting)
        }
        """,
        """
        using
        first
        first
        using
        first root
        first root
        using
        last
        last
        using
        last root
        last root
        using
        last root
        last root
        using
        again
        again
        hidden 1, hidden 2
        open 1, open 2
        public 3, virtual 3
        grump, grump
        generic, generic
        generic root, generic root
        override, override
        Brave

        """,
        WithLibrary);

    /// <summary>
    /// A .NET interface can hide a member of the one that it extends. The two are apart, so each can have its own
    /// implementation. A member that an interface of the program overrides has one with it.
    /// </summary>
    [Fact]
    public Task HidingMembersOfDotNetInterfaces_AreImplementedApart() => AssertRunsAsync(
        """
        import System
        class First : ITextOrigin { override let IOrigin.Value: Any = 1; override let Value: String = "text" }
        class Second : ITextOrigin, INumberOrigin {
            override let IOrigin.Value: String = "origin"
            override let ITextOrigin.Value: String = "text"
            override let INumberOrigin.Value: Int = 3
        }
        interface Resource : IDisposable, ICloneable { override func Dispose(); override func Clone(): String }
        class File : Resource { override func IDisposable.Dispose() { Print("file") }; override func Resource.Clone(): String = "copy" }
        func Main() {
            Print(Clients.Values(First()))
            Print("${Clients.Values(Second())} ${(Second() as INumberOrigin).Value}")
            let resource: Resource = File()
            resource.Dispose()
            Clients.Use(resource)
            Print("${resource.Clone().Length} ${Clients.Copy(resource)}")
        }
        """,
        """
        text 1
        text origin 3
        file
        using
        file
        4 copy

        """,
        WithLibrary);

    /// <summary>
    /// What Silk cannot declare cannot be implemented explicitly either (rule 10.5.4), and the error says why.
    /// </summary>
    [Fact]
    public void MembersOfDotNetInterfaces_AreCheckedLikeThoseOfTheProgram() => AssertDiagnostics(
        WithLibrary,
        """
        import System
        class A : IGreeter {
            override let Target: String = ""
            override let IGreeter.Nick: String = ""
            override func IGreeter.Quote(text: String): String = text
            override func IGreeter.Echo(value: Int): Int = value
            override func IGreeter.Missing() { }
        }
        class B : ISignals {
            override let ISignals.Rang: Int = 1
            override func ISignals.Zero(): Int = 1
        }
        class C : ILabeled {
            override func ILabeled.Name(): String = "c"
            override func ILabeled.Shout(): String = ""
        }
        class D : IDefaultIn { override func IDefaultIn.Peek(value: Int): Int = 1 }
        class E : IWideStamp { override func IWideStamp.Mark(text: String): String = text }
        class F : IDisposable {
            func IDisposable.Dispose() { }
            override func System.IDisposable.Dispose() { }
        }
        class G : Hermit() { override func IDisposable.Dispose() { } }
        class H : ILetter { override let ILetter.Letter: String = "" }
        class I : IWorker { override func IWorker.Work(hours: Int) = hours }
        class J : Demanding.IInherited { override func IDisposable.Dispose() { } }
        interface K : IGreeter { override var IGreeter.Greeting: String get() = "" }
        class L : ILoudGreeter, K { override let Target: String = "" }
        struct M(var N: Int) : ICountedGreeter {
            override let Target: String = ""
            override mutating func ICountedGreeter.Count() { N += 1 }
        }
        struct N(titles: IShelf) : IShelf { override let IShelf.Titles = titles.Titles }
        class O(titles: IShelf) : IShelf { override let IShelf.Titles = titles.Titles }
        class P : IGreeter { override let Target: String = ""; override func IGreeter.Quote(): String = "" }
        class Q : IOpenSecret, ISecret { override func ISecret.Read(secret: ISecret): String = "" }
        func Main() { C().Name(); F().Dispose(); Print(M(1).Greeting) }
        """,
        "SILK2313 5:28: 'IGreeter' has no member that 'IGreeter.Quote' could implement",
        "SILK2226 6:28: 'A' cannot implement 'IGreeter.Echo' because Silk cannot declare generic methods yet",
        "SILK2313 7:28: 'IGreeter' has no member that 'IGreeter.Missing' could implement",
        "SILK2226 10:27: 'B' cannot implement 'ISignals.Rang' because Silk cannot declare events yet",
        "SILK2226 11:28: 'B' cannot implement 'ISignals.Zero' because Silk cannot declare static abstract members yet",
        "SILK2226 15:28: 'C' cannot implement 'ILabeled.Shout' because it is not virtual in .NET",
        "SILK2226 17:49: 'D' cannot implement 'IDefaultIn.Peek' because Silk cannot declare 'in' parameters yet",
        "SILK2313 18:49: 'IWideStamp' has no member that 'IWideStamp.Mark' could implement",
        "SILK2310 20:22: 'IDisposable.Dispose' must be marked 'override' because it implements an interface member",
        "SILK2320 21:38: 'F' already implements 'IDisposable.Dispose' explicitly",
        "SILK2311 23:36: 'G' does not list 'IDisposable', so it cannot implement 'IDisposable.Dispose'",
        "SILK2211 24:42: Property 'Letter' must have a setter because 'ILetter.Letter' has one",
        "SILK2009 25:62: Cannot convert type 'Int' to 'String'",
        "SILK2226 26:11: 'J' cannot implement 'IEvent.Changed' because Silk cannot declare events yet",
        "SILK2267 28:25: 'L' inherits 'Greeting' from both 'ILoudGreeter' and 'K'; override it to choose one",
        "SILK2015 33:57: An array property in a struct body is not yet supported by the compiler",
        "SILK2313 35:79: 'IGreeter' has no member that 'IGreeter.Quote' could implement",
        "SILK2313 36:56: 'ISecret' has no member that 'ISecret.Read' could implement",
        "SILK2315 37:19: 'C' implements 'ILabeled.Name' only for 'ILabeled'; use it on '(C() as ILabeled)'",
        "SILK2285 37:53: Calling the default 'IGreeter.Greeting' would change a copy of 'M', because its 'ICountedGreeter.Count' is 'mutating'; convert it to 'IGreeter' first and use that value, as in 'let i: IGreeter = M(1)'");

    // The example of rule 4.10.6 in the language specification.
    private const string Example = """
        interface Reader {
            func Next(): String
            func Both(): String = Next() + Next()
        }

        interface Counter {
            func Next(): Int
            let Next2: Int
        }

        open class Lines : Reader, Counter {
            var Count: Int = 0

            override func Reader.Next(): String = "line ${(self as Counter).Next()}"
            override func Counter.Next(): Int { Count++; return Count }
            override let Counter.Next2: Int = 2
        }

        class Loud : Lines(), Reader {
            override func Next(): String = "LINE"
        }

        """;

    [Fact]
    public Task ExampleOfTheSpecification() => AssertRunsAsync(
        $$"""
        {{Example}}
        func Main() {
            let lines = Lines()
            Print((lines as Reader).Both())
            Print((lines as Counter).Next2)
            Print((Loud() as Reader).Next())
            Print((Loud() as Counter).Next())
        }
        """,
        "line 1line 2\n2\nLINE\n1\n");

    [Fact]
    public void ExampleOfTheSpecification_IsAnErrorOnTheClass() => AssertDiagnostics(
        $"{Example}\nfunc Main() {{ Lines().Next() }}",
        "SILK2315 23:23: 'Lines' implements 'Next' only for 'Reader' and 'Counter'; use it on '(Lines() as Reader)' or '(Lines() as Counter)'");

    /// <summary>
    /// The branches need no common type, because each is converted to the type of the interface member.
    /// </summary>
    [Fact]
    public async Task ConditionalValues_TakeTheTypeOfTheInterfaceMember()
        => await AssertRunsAsync(
            """
            interface A { func H(c: Bool): Any; let P: Any }
            class C : A { override func A.H(c: Bool) = c ? 1 : "a"; override let A.P = true ? 'p' : 2 }
            func Main() { let a: A = C(); Print(a.H(true)); Print(a.H(false)); Print(a.P) }
            """,
            "1\na\np\n");

    private const string Counts =
        "interface I { func Inc(); func Get(): Int; var P: Int; func Twice() { Inc(); Inc() } }\n"
        + "struct S(var N: Int) : I { override mutating func Inc() { N += 1 }; override func Get(): Int = N; override var P: Int = 1 }\n"
        + "struct E(var N: Int) : I { override mutating func I.Inc() { N += 1 }; override func Get(): Int = N; override var I.P: Int = 1 }\n"
        + "func Main() { var s = S(1); var e = E(1); let x: Any = e; # }";
    private const string Self = "interface I { func Inc(); func Twice() { Inc(); Inc() } }\nstruct S(var N: Int) : I { override mutating func Inc() { N += 1 }\nmutating func Up() { # } }\nfunc Main() { var s = S(1); s.Up(); Print(s.N) }";
    private const string Two = "interface A { func F(): Int }; interface B { func F(): String }\nclass K : A, B { override func A.F() = 1; override func B.F() = \"b\" }\nfunc Main() { let s: String = #; Print(s) }";
    private const string Settable = "interface A { let P: Int }; interface B { var P: Int }; open class Base(let b: Int)\nclass C : A, B { override let A.P: Int = 1; override var B.P: Int = 2 }; struct S : A, B { override let A.P: Int = 1; override var B.P: Int = 2 }\nclass D() : Base(5) { func T(c: C, s: S) { #; let b2 = b; Print(b2) } }\nfunc Main() { D().T(C(), S()) }";
    private const string Base = "interface I { func F(): Int }; open class A : I { override func I.F(): Int = 1 }\nclass B : A() { func F(): Int = # }\nfunc Main() { Print(B().F()) }";
    private const string Defaults = "interface L { func F() = \"L\" }; interface R { func F() = \"R\" }; interface L2 : L; interface R2 : R\nclass C : L2, R2 { override func F() = # }\nfunc Main() { Print(C().F()) }";
    private const string Joined = "interface B { func F(): String }; interface J : B { override func B.F() = \"J\" }; interface K : B { override func B.F() = \"K\" }\nopen class X { func F() = 1 }\nclass D : X(), J, K { # }\nfunc Main() { Print((D() as B).F()) }";
    private const string Records = "import System\ninterface G : IUserRecord, IOtherRecord { # }\nfunc Main() { }\nclass C : G { override let Id: Int = 4 }";
    private const string Text = "struct S(var N: Int) { mutating func Up() { N = 2 }; override func ToString(): String { # } }\nfunc Main() { Print(S(1)) }";

    /// <summary>
    /// What an error advises works where it is given: the program, with it in place of the <c>#</c>, then compiles, and a change of a
    /// struct is not lost.
    /// </summary>
    [Theory]
    [InlineData(Counts, "s.Twice()", "SILK2285 4:61: Calling the default 'I.Twice' would change a copy of 'S', because its 'Inc' is 'mutating'; convert it to 'I' first and use that value, as in 'let i: I = s'", "let i: I = s; i.Twice(); Print(i.Get())", "3\n")]
    [InlineData(Self, "Twice()", "SILK2285 3:22: Calling the default 'I.Twice' would change a copy of 'S', because its 'Inc' is 'mutating'; convert it to 'I' first and use that value, as in 'let i: I = self'", "let i: I = self; i.Twice(); self = i as S", "3\n")]
    [InlineData(Counts, "e.Inc()", "SILK2315 4:61: 'E' implements 'I.Inc' only for 'I'; convert it to 'I' first and use that value, as in 'let i: I = e'", "let i: I = e; i.Inc(); Print(i.Get())", "2\n")]
    [InlineData(Counts, "e.P = 3", "SILK2315 4:61: 'E' implements 'I.P' only for 'I'; convert it to 'I' first and use that value, as in 'let i: I = e'", "let i: I = e; i.P = 3; Print(i.P)", "3\n")]
    [InlineData(Counts, "e.P += 3", "SILK2315 4:61: 'E' implements 'I.P' only for 'I'; convert it to 'I' first and use that value, as in 'let i: I = e'", "let i: I = e; i.P += 3; Print(i.P)", "4\n")]
    [InlineData(Counts, "Print(e.P)", "SILK2315 4:67: 'E' implements 'I.P' only for 'I'; use it on '(e as I)'", "Print((e as I).P)", "1\n")]
    [InlineData(Counts, "if x is E { x.Inc() }", "SILK2315 4:73: 'E' implements 'I.Inc' only for 'I'; use it on '(x as I)'", "if x is E { (x as I).Inc(); Print((x as I).Get()) }", "2\n")]
    [InlineData(Two, "K().F()", "SILK2315 3:35: 'K' implements 'F' only for 'A' and 'B'; use it on '(K() as A)' or '(K() as B)'", "(K() as B).F()", "b\n")]
    [InlineData(Settable, "c.P = 3", "SILK2315 3:46: 'C' implements 'P' only for 'A' and 'B'; use it on '(c as B)'", "(c as B).P = 3; Print((c as B).P)", "3\n5\n")]
    [InlineData(Settable, "s.P += 3", "SILK2315 3:46: 'S' implements 'P' only for 'A' and 'B'; convert it to 'B' first and use that value, as in 'let b3: B = s'", "let b3: B = s; b3.P += 3; Print(b3.P)", "5\n5\n")]
    [InlineData(Base, "super.F()", "SILK2315 2:39: 'A' implements 'I.F' only for 'I'; use it on '(self as I)'", "(self as I).F()", "1\n")]
    [InlineData(Defaults, "super.F()", "SILK2269 2:46: 'super.F' could mean 'L.F' or 'R.F'; name one with 'super<L2>' or 'super<R2>'", "super<L2>.F() + super<R2>.F()", "LR\n")]
    [InlineData(Joined, "", "SILK2267 3:19: 'D' inherits 'F' from both 'J' and 'K'; implement it explicitly, as 'override func B.F'", "override func B.F() = \"D\"", "D\n")]
    [InlineData(Records, "", "SILK2267 2:28: 'G' inherits 'Id' from both 'IUserRecord' and 'IOtherRecord'; implement it explicitly, as 'override var IRecord.Id'", "override var IRecord.Id: Any get() = 9", "")]
    [InlineData(Text, "N = 3; return \"\"", "SILK2087 1:89: Cannot change 'N' because 'S.ToString' must not change the struct; to change a copy, copy 'self' into a 'var' first", "var t = self; t.N = 3; return \"${t.N}\"", "3\n")]
    [InlineData(Text, "Up(); return \"\"", "SILK2105 1:89: Cannot call 'mutating' method 'S.Up' because 'S.ToString' must not change the struct; to change a copy, copy 'self' into a 'var' first", "var t = self; t.Up(); return \"${t.N}\"", "2\n")]
    public async Task Advice_LeadsToAProgramThatWorks(string program, string wrong, string error, string advised, string output)
    {
        AssertDiagnostics(WithLibrary, program.Replace("#", wrong, StringComparison.Ordinal), error);
        await AssertRunsAsync(program.Replace("#", advised, StringComparison.Ordinal), output, WithLibrary);
    }

    [Fact]
    public void AssignmentOfAnExplicitLet_HasNoAdvice()
        => AssertDiagnostics(
            "interface A { let P: Int }\nstruct S : A { override let A.P: Int = 1 }\nfunc Main() { var s = S(); s.P = 3 }",
            "SILK2315 3:30: 'S' implements 'A.P' only for 'A'");

    /// <summary>
    /// On <c>super</c>, the interface would run the member that the code is in again, or another one of the type.
    /// </summary>
    [Theory]
    [InlineData("class B : A(), I { override func F(): Int = super.F() }")]
    [InlineData("class B : A(), I { override func I.F(): Int = super.F() }")]
    [InlineData("class B : A(), I { override func I.F(): Int = 2; func G(): Int = super.F() }")]
    [InlineData("interface B : J { override func F(): Int = super.F() }")]
    [InlineData("interface B : J { override func I.F(): Int = super<J>.F() }")]
    [InlineData("struct B : J { override func I.F(): Int = super.F() }")]
    public void SuperThatTheInterfaceDoesNotReach_HasNoAdvice(string type)
        => AssertDiagnostics(
            $"interface I {{ func F(): Int }}; open class A : I {{ override func I.F(): Int = 1 }}; interface J : I {{ override func I.F(): Int = 1 }}\n{type}\nfunc Main() {{ }}",
            $"SILK2315 2:{type.LastIndexOf("F()", StringComparison.Ordinal) + 1}: '{(type.Contains("A()", StringComparison.Ordinal) ? "A" : "J")}' implements 'I.F' only for 'I', so 'super' cannot reach it");
}
