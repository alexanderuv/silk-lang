using Silk.Testing;

namespace Silk.Integration.Tests;

/// <summary>
/// Which member runs for one of an interface: the same in one program as with a part of it in a library.
/// </summary>
public sealed class InterfaceMemberTests
{
    /// <summary>
    /// An explicit body in an interface is a default, so what a struct has itself comes first, also a generated <c>Equals</c>.
    /// </summary>
    [Fact]
    public Task GeneratedEquals_ComesBeforeAnExplicitDefault() => new SplitProgram(
        """
        public interface Compared { func Equals(other: Point): Bool }
        public interface Never : Compared { override func Compared.Equals(other: Point): Bool = false }
        public struct Point(let X: Int) : Never
        """,
        """
        struct Here(let X: Int) : NeverHere
        interface ComparedHere { func Equals(other: Here): Bool }
        interface NeverHere : ComparedHere { override func ComparedHere.Equals(other: Here): Bool = false }
        func Main() { Print("${(Point(1) as Compared).Equals(Point(1))} ${(Here(1) as ComparedHere).Equals(Here(1))}") }
        """).AssertSameAsync("true true\n");

    /// <summary>
    /// The explicit implementation that the struct declares itself runs for the interface, and the generated one for the struct.
    /// </summary>
    [Fact]
    public Task ExplicitEqualsOfTheStruct_ComesBeforeTheGeneratedOne() => new SplitProgram(
        """
        public interface Compared { func Equals(other: Point): Bool }
        public struct Point(let X: Int) : Compared { override func Compared.Equals(other: Point): Bool = false }
        """,
        """
        func Main() { Print("${(Point(1) as Compared).Equals(Point(1))} ${Point(1).Equals(Point(1))}") }
        """).AssertSameAsync("false true\n");

    /// <summary>
    /// What a type has itself or inherits comes before a default, also before an explicit one, in a class and in a struct.
    /// </summary>
    [Fact]
    public Task OwnAndInheritedMembers_ComeBeforeAnExplicitDefault() => new SplitProgram(
        """
        public interface A { func F(): String = "A"; let P: String }
        public interface J : A { override func A.F() = "J"; override var A.P: String get() = "J" }
        public open class Base { func F() = "base"; let P: String = "base" }
        """,
        """
        struct S : J { override func F() = "own"; override var P: String get() = "own" }
        class C : J { override func F() = "own"; override let P: String = "own" }
        class D : Base(), J
        class N : J
        func Show(a: A) { Print("${a.F()} ${a.P}") }
        func Main() { Show(S()); Show(C()); Show(D()); Show(N()) }
        """).AssertSameAsync("own own\nown own\nbase base\nJ J\n");

    /// <summary>
    /// A default does not run where a class has a member like it whose type does not fit.
    /// </summary>
    [Fact]
    public Task MemberThatDoesNotFit_ComesBeforeADefault() => new SplitProgram(
        """
        public interface I { func F(): String = "I"; var P: String get() = "I" }
        public open class Q { func F(): Any = 1; let P: Any = 1 }
        public abstract class D : Q(), I
        """,
        """
        class E : D()
        func Main() { }
        """).AssertSameAsync("SILK2198 1:7: 'E' does not implement 'I.F(): String' and 'I.P: String'");

    /// <summary>
    /// An explicit default runs beside a member that does not fit.
    /// </summary>
    [Fact]
    public Task MemberThatDoesNotFit_IsApartFromAnExplicitDefault() => new SplitProgram(
        """
        public interface I { func F(): String; let P: String }
        public interface J : I { override func I.F() = "J"; override var I.P: String get() = "J" }
        public open class Q { func F(): Any = 1; let P: Any = 2 }
        public abstract class D : Q(), J
        """,
        """
        class E : D()
        func Main() { let e = E(); Print("${(e as I).F()} ${(e as I).P} ${e.F()} ${e.P}") }
        """).AssertSameAsync("J J 1 2\n");

    /// <summary>
    /// A member that is not <c>public</c> cannot implement one of an interface, but hides the default.
    /// </summary>
    [Fact]
    public Task ProtectedMember_ComesBeforeADefault() => new SplitProgram(
        """
        public interface I { func F(): String = "I" }
        public open class Q { protected func F() = "Q" }
        """,
        """
        class C : Q(), I
        func Main() { }
        """).AssertSameAsync("SILK2340 1:16: 'Q.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override func I.F'");

    /// <summary>
    /// Of two defaults in unrelated interfaces, none runs.
    /// </summary>
    [Fact]
    public Task TwoDefaults_AreAmbiguous() => new SplitProgram(
        """
        public interface I { func F(): String }
        public interface A : I { override func F() = "A" }
        public interface B : I { override func F() = "B" }
        public abstract class D : A
        """,
        """
        class C : D(), B
        func Main() { }
        """).AssertSameAsync("SILK2267 1:16: 'C' inherits 'F' from both 'A' and 'B'; override it to choose one");

    /// <summary>
    /// The default of the most specific interface runs, also if a base class has a less specific one.
    /// </summary>
    [Fact]
    public Task MostSpecificDefault_Runs() => new SplitProgram(
        """
        public interface I { func F() = "I"; var P: String get() = "I" }
        public interface A : I { override func F() = "A"; override var P: String get() = "A" }
        public open class Base : I
        """,
        """
        class C : Base(), A
        func Main() { let i: I = C(); Print("${i.F()} ${i.P} ${(Base() as I).F()}") }
        """).AssertSameAsync("A A I\n");

    /// <summary>
    /// A member of a base class that implements nothing there does so where a subclass lists the interface.
    /// </summary>
    [Fact]
    public Task MemberOfABaseClassWithoutTheInterface_ImplementsIt() => new SplitProgram(
        """
        public interface I { func F() = "I" }
        public open class Q { open func F() = "Q" }
        public open class R : Q()
        """,
        """
        class C : R(), I { override func F() = "C" }
        class D : R(), I
        func Main() { Print("${(C() as I).F()} ${(D() as I).F()}") }
        """).AssertSameAsync("C Q\n");

    /// <summary>
    /// An abstract class leaves a member to its subclasses, which also can have a default for it.
    /// </summary>
    [Fact]
    public Task MemberLeftOut_IsImplementedBelow() => new SplitProgram(
        """
        public interface I { func F(): Any; let P: Any }
        public abstract class A : I { func Show() = "${(self as I).F()} ${(self as I).P}" }
        """,
        """
        interface J : I { override func F(): String = "J"; override var P: String get() = "J" }
        class C : A() { override func F(): String = "C"; override let P: String = "C" }
        class D : A(), J
        func Main() { Print("${C().Show()} ${D().Show()}") }
        """).AssertSameAsync("C C J J\n");

    /// <summary>
    /// One member runs for all interface members with its name that it fits.
    /// </summary>
    [Fact]
    public Task OneMember_ImplementsTheMembersOfTwoInterfaces() => new SplitProgram(
        """
        public interface I { func F(): Any }
        public interface K { func F(): String }
        public open class Q { open func F(): String = "Q" }
        public open class R : Q(), I
        """,
        """
        class C : R(), K { override func F() = "C" }
        class D : R(), K
        func Main() { let c = C(); let d = D(); Print("${(c as I).F()} ${(c as K).F()} ${(d as I).F()} ${(d as K).F()}") }
        """).AssertSameAsync("C C Q Q\n");

    /// <summary>
    /// On <c>super</c>, the default runs that the objects of the base class have.
    /// </summary>
    [Fact]
    public Task Super_RunsTheDefaultOfTheClosestInterface() => new SplitProgram(
        """
        public interface I { func F() = "I"; var P: String get() = "I" }
        public interface J : I { override func F() = "J"; override var P: String get() = "J" }
        public open class Base : J
        """,
        """
        class C : Base() { override func F() = "C ${super.F()}"; override var P: String get() = "C ${super.P}" }
        class D : J { override func F() = "D ${super.F()}"; override var P: String get() = "D ${super.P}" }
        func Main() { let c: I = C(); let d: I = D(); Print("${c.F()} ${c.P} ${d.F()} ${d.P}") }
        """).AssertSameAsync("C J C J D J D J\n");

    /// <summary>
    /// Where an interface of C# settles a conflict with a body that no program can name, that body runs unless the type implements the member explicitly.
    /// </summary>
    [Fact]
    public Task SettledConflict_IsTheSameForStructsAndClasses() => new SplitProgram(
        """
        public open class C : IMixedSource
        public struct S : IMixedSource
        public open class E : IMixedSource { override func INumberSource.Read(): Int = 3 }
        """,
        """
        struct T : IMixedSource { override func INumberSource.Read(): Int = 4 }
        class D : C()
        func Show(s: IMixedSource) { Print("${(s as INumberSource).Read()} ${(s as ITextSource).Read()}") }
        func Main() { Show(C()); Show(S()); Show(E()); Show(T()); Show(D()) }
        """).AssertSameAsync("1 text\n1 text\n3 text\n4 text\n1 text\n");

    /// <summary>
    /// A default of C# that no program can name runs until a type implements the member.
    /// </summary>
    [Fact]
    public Task BodyNoProgramCanName_IsReplaced() => new SplitProgram(
        """
        public open class C : INumberReader
        public abstract class A : INumberReader
        """,
        """
        class D : C(), INumberReader { override func Read(): Int = 2 }
        class E : A() { override func Read(): Int = 3 }
        class F : A()
        func Main() { Print("${(C() as INumberSource).Read()} ${(D() as INumberSource).Read()} ${(E() as INumberSource).Read()} ${(F() as INumberSource).Read()}") }
        """).AssertSameAsync("1 2 3 1\n");

    /// <summary>
    /// A hidden member of a C# class implements the member of an interface whose type it has, but is not the one that a name means.
    /// </summary>
    [Fact]
    public Task HiddenMemberOfDotNet_Implements() => new SplitProgram(
        """
        public interface I { func Load(): Any; let Origin: Any }
        public open class C : RemixTape(), I
        """,
        """
        class D : C()
        class E : RemixTape(), I
        func Main() { let d = D(); Print("${(d as I).Load()} ${(d as I).Origin} ${d.Load()} ${(E() as I).Load()}") }
        """).AssertSameAsync("Tape.Load Tape.Origin RemixTape.Load Tape.Load\n");

    /// <summary>
    /// What a C# class implements explicitly for its own interface comes before a default of Silk.
    /// </summary>
    [Fact]
    public Task ImplementationOfDotNet_ComesBeforeADefault() => new SplitProgram(
        """
        public interface J : IGreeter { override var IGreeter.Target: String get() = "J" }
        public open class C : Hermit(), J
        """,
        """
        class D : C()
        class E : Hermit(), J
        func Main() { Print("${(D() as IGreeter).Target} ${(E() as IGreeter).Target}") }
        """).AssertSameAsync("hermit hermit\n");

    /// <summary>
    /// A method named like an accessor does not implement the property, although .NET would match them.
    /// </summary>
    [Fact]
    public Task AccessorName_IsNoImplementation() => new SplitProgram(
        """
        public interface I { let P: String }
        public open class Q { open func get_P() = "Q" }
        """,
        """
        class C : Q(), I
        func Main() { }
        """).AssertSameAsync("SILK2330 1:16: The method 'Q.get_P' cannot implement the getter of 'I.P'; implement the property explicitly, as 'override let I.P'");

    /// <summary>
    /// A member that a class implements only explicitly is not one of its subclasses.
    /// </summary>
    [Fact]
    public Task MemberOfInterfaceJoinedInTheLibrary_IsOnlyInItsInterface() => new SplitProgram(
        """
        public interface A { let F: String }
        public interface B { let F: Any }
        public interface E : A, B { override let F: String }
        public abstract class C0 : A, B { override let B.F: Any = "eB" }
        public abstract class C1 : C0(), E
        """,
        """
        class C2 : C1(), E { override let F: String = "c" }
        func Use(c: C1) { Print(c.F) }
        func Main() { Use(C2()) }
        """).AssertKnownBugAsync(
        585,
        expected: "SILK2315 2:27: 'C0' implements 'B.F' only for 'B'; convert it to 'B' first",
        whole: "SILK2315 2:27: 'C0' implements 'B.F' only for 'B'; convert it to 'B' first",
        split: "c\n");

    /// <summary>
    /// An interface that the program cannot use does not change which member a use means.
    /// </summary>
    [Fact]
    public Task PropertyBesideOneOfAnInternalInterface_IsTheSame() => new SplitProgram(
        """
        internal interface A { let F: Any }
        public interface B { let F: String }
        public interface G { let F: Any }
        public abstract class C0 : A, B, G
        """,
        """
        abstract class C1 : C0(), G
        class C3 : C1(), B { override let F: String = "c3"; override let B.F: String = "eB3" }
        func Use(c: C1) { Print(c.F) }
        func Main() { Use(C3()) }
        """).AssertKnownBugAsync(
        586,
        expected: "eB3\n",
        whole: "eB3\n",
        split: "c3\n");

    /// <summary>
    /// A hidden member of C# that does not fit the override in another interface implements neither.
    /// </summary>
    [Fact]
    public Task MostSpecificTypeOfAllInterfaces_IsLookedFor() => new SplitProgram(
        """
        public interface P { func Load(): Any }
        public interface P2 : P { override func Load(): String }
        public abstract class K : CountedTape(), P2
        """,
        """
        class A : K()
        func Main() { }
        """).AssertSameAsync("SILK2198 1:7: 'A' does not implement 'P2.Load(): String'");

    /// <summary>
    /// Defaults do not conflict where a member of the .NET base class comes before them.
    /// </summary>
    [Fact]
    public Task DefaultsBesideAMemberOfDotNet_AreNotAmbiguous() => new SplitProgram(
        """
        public interface P { func Load(): Any }
        public interface P2 : P { override func Load(): String }
        public interface P3 : P { override func Load(): Any = "p3" }
        public interface X : P { override func P.Load(): Any = "x" }
        public abstract class K : CountedTape(), P3
        """,
        """
        abstract class A : K(), X, P2
        func Main() { }
        """).AssertSameAsync("");

    /// <summary>
    /// The member of a .NET base class comes before an explicit default and an implicit one.
    /// </summary>
    [Fact]
    public Task MemberOfDotNet_RunsInsteadOfDefaults() => new SplitProgram(
        """
        public interface P { func Load(): Any }
        public interface P3 : P { override func Load(): Any = "p3" }
        public interface X : P { override func P.Load(): Any = "x" }
        public abstract class K : CountedTape(), P3
        """,
        """
        class A : K(), X
        func Main() { Print((A() as P).Load()) }
        """).AssertSameAsync("Tape.Load\n");

    /// <summary>
    /// A member means the first interface that has it, also if a class of another language is between.
    /// </summary>
    [Fact]
    public Task InterfacesBelowAnotherLanguage_HaveTheSameOrder() => new SplitProgram(
        """
        public interface A { func F(): String }
        public interface B { func F(): String; func G(): String }
        public abstract class C0 : A, B
        """,
        """
        abstract class C2 : C1() { override func G() = "g" }
        class D : C2(), A, B { override func A.F() = "A"; override func B.F() = "B" }
        func Use(x: C2) = x.F()
        func Main() { Print(Use(D())) }
        """)
    {
        Between = "public abstract class C1 : C0()",
    }.AssertSameAsync("A\n");

    /// <summary>
    /// What a class implements for an interface that the program cannot use stays implemented.
    /// </summary>
    [Fact]
    public Task ExplicitMemberForAnInternalInterface_IsKept() => new SplitProgram(
        """
        internal interface G { func Load(): Any }
        internal interface H : G { override func Load(): String }
        public abstract class A : Tape(), H { override func H.Load(): String = "a"
            func Show() { Print("${(self as H).Load()} ${(self as G).Load()}") } }
        """,
        """
        class M : A()
        func Main() { M().Show() }
        """).AssertSameAsync("a a\n");

    /// <summary>
    /// A subclass keeps the explicit property that a class of the library has for an internal interface.
    /// </summary>
    [Fact]
    public Task ExplicitPropertyForAnInternalInterface_IsKept() => new SplitProgram(
        """
        internal interface G { let Origin: Any }
        internal interface H : G { override let Origin: String }
        public abstract class A : Tape(), H { override let H.Origin: String = "a"
            func Show() { Print("${(self as H).Origin} ${(self as G).Origin}") } }
        """,
        """
        class M : A()
        func Main() { M().Show() }
        """).AssertSameAsync("a a\n");

    /// <summary>
    /// A property without the setter of the interface does not implement it.
    /// </summary>
    [Fact]
    public Task SetterOfAnInternalInterface_IsMissing() => new SplitProgram(
        """
        internal interface G { var Origin: Any get() = "G" set(v) { Print("set") } }
        public abstract class A : Tape(), G { func Show() { (self as G).Origin = 1; Print((self as G).Origin) } }
        """,
        """
        class M : A()
        func Main() { M().Show() }
        """).AssertKnownBugAsync(
        599,
        expected: "SILK2198 1:7: 'M' does not implement 'G.Origin: Any'",
        whole: "SILK2198 1:7: 'M' does not implement 'G.Origin: Any'",
        split: "set\nTape.Origin\n");

    /// <summary>
    /// Both members have an implementation, so none is missing.
    /// </summary>
    [Fact]
    public Task ImplementationInAnotherLanguage_Counts() => new SplitProgram(
        """
        public interface I1 { func F(): String }
        public interface I2 { func F(): String }
        public abstract class C0 : I2
        """,
        """
        abstract class C2 : C1(), I1
        class D : C2(), I1 { override func I1.F() = "1" }
        func Main() { let d = D(); Print("${(d as I1).F()} ${(d as I2).F()}") }
        """)
    {
        Between = "public abstract class C1 : C0(), I2 { override func I2.F() = \"x\" }",
    }.AssertKnownBugAsync(
        601,
        expected: "1 x\n",
        whole: "1 x\n",
        split: "SILK2198 2:7: 'D' does not implement 'C0.F(): String'");

    /// <summary>
    /// A class whose base class implements the member does not get it from an explicit default instead.
    /// </summary>
    [Theory]
    [InlineData("func Load(): Any", "func Load(): String", "func P2.Load() = \"j\"", "Load()", "Load(): String")]
    [InlineData("let Origin: Any", "let Origin: String", "var P2.Origin: String get() = \"j\"", "Origin", "Origin: String")]
    public Task ExplicitDefault_DoesNotReplaceAHiddenMember(string member, string overriding, string @default, string use, string missing) => new SplitProgram(
        $$"""
        public interface P { {{member}} }
        public interface P2 : P { override {{overriding}} }
        public interface J : P2 { override {{@default}} }
        public open class K : CountedTape(), P
        """,
        $$"""
        class B : K(), J
        func Main() { Print((B() as P2).{{use}}) }
        """).AssertSameAsync($"SILK2198 1:7: 'B' does not implement 'P2.{missing}'");

    /// <summary>
    /// An override for one interface does not implement a member of another that the class does not list.
    /// </summary>
    [Fact]
    public Task OverrideForAnotherInterface_LeavesTheOneOfDotNet() => new SplitProgram(
        """
        public interface E { let P: String }
        public abstract class C : X(), E
        """,
        """
        class D : C() { override var P: String get() = "DP" set(value) { Print("D=$value") } }
        func Main() { let d: Any = D(); Print("${(d as I).P} ${(d as E).P}"); (d as I).P = "1" }
        """)
    {
        OtherLanguage = """
        public interface I { var P: String get() = "IP" set(value) { Print("I=$value") } }
        public open class X : I
        """,
    }.AssertSameAsync("IP DP\nI=1\n");

    /// <summary>
    /// A property with a setter has the type of what it implements.
    /// </summary>
    [Fact]
    public Task SetterThatDoesNotFitADefault_IsReported() => new SplitProgram(
        """
        public interface P { let Origin: Any }
        public interface P3 : P { override var Origin: Any get() = "P3" }
        public open class C0 : RemixTape(), P
        public open class C1 : C0() { override var Origin: String get() = "C1" set(v) { } }
        """,
        """
        class C3 : C1(), P3
        func Main() { Print("${(C3() as P).Origin} ${(C3() as P3).Origin}") }
        """).AssertKnownBugAsync(
        609,
        expected: "SILK2225 1:18: 'C3' cannot inherit both 'C1.Origin' and 'P3.Origin' because no return type fits both",
        whole: "SILK2225 1:18: 'C3' cannot inherit both 'C1.Origin' and 'P3.Origin' because no return type fits both",
        split: "C1 C1\n");

    /// <summary>
    /// An override implements the members that the library leaves out, also below a class that overrides some of them.
    /// </summary>
    [Fact]
    public Task OverrideBelowAnotherLanguage_ImplementsAll() => new SplitProgram(
        """
        public interface P { let W: Any; let V: Any }
        public interface P2 : P { override let W: String; override let V: String }
        public open class X { open let W: Any = "x"; open let V: Any = "x" }
        public abstract class K : X(), P2
        """,
        """
        class B : M() { override let W: String = "b"; override let V: String = "b" }
        func Main() { Print("${(B() as P).W} ${(B() as P2).W}") }
        """)
    {
        Between = "public abstract class M : K() { override let W: String = \"m\" }",
    }.AssertKnownBugAsync(
        610,
        expected: "b b\n",
        whole: "b b\n",
        split: "SILK2198 1:7: 'B' does not implement 'P2.W: String'");

    /// <summary>
    /// The closest member of Silk comes before what a C# class implements explicitly, also if it does not fit.
    /// </summary>
    [Fact]
    public Task ExplicitMemberOfDotNet_ComesAfterOneOfSilk() => new SplitProgram(
        """
        public abstract class A : X() { func F(): Any = 2 }
        public abstract class B : A(), I
        """,
        """
        class C : B()
        func Main() { Print((C() as I).F()) }
        """)
    {
        OtherLanguage = """
        public interface I { func F(): String }
        public open class X : I { override func I.F() = "X" }
        """,
    }.AssertKnownBugAsync(
        613,
        expected: "SILK2198 1:7: 'C' does not implement 'I.F(): String'",
        whole: "SILK2198 1:7: 'C' does not implement 'I.F(): String'",
        split: "X\n");

    /// <summary>
    /// A use that finds nothing gets the error about the explicit default.
    /// </summary>
    [Fact]
    public Task ProtectedMemberBesideAnExplicitDefault_IsTheSameError() => new SplitProgram(
        """
        public interface I { func F(): String }
        public interface J : I { override func I.F() = "J" }
        public open class A { protected func F() = "A" }
        public open class B : A(), J
        """,
        """
        func Main() { Print(B().F()) }
        """).AssertKnownBugAsync(
        614,
        expected: "SILK2315 1:25: 'J' implements 'I.F' only for 'I'; convert it to 'I' first",
        whole: "SILK2315 1:25: 'J' implements 'I.F' only for 'I'; convert it to 'I' first",
        split: "SILK2066 1:25: 'F' is protected and cannot be used here");

    /// <summary>
    /// Two defaults conflict in an abstract class, also over a C# class that implements the member explicitly.
    /// </summary>
    [Fact]
    public Task DefaultsOverAnExplicitMemberOfDotNet_AreAmbiguous() => new SplitProgram(
        """
        public interface S2 : ILoader { override func Load(): String = "S2" }
        public interface S3 : ILoader { override func Load(): String = "S3" }
        public abstract class A0 : ExplicitLoader(), S2
        """,
        """
        abstract class A3 : A0(), S3
        func Main() { }
        """).AssertKnownBugAsync(
        616,
        expected: "SILK2267 1:27: 'A3' inherits 'Load' from both 'S2' and 'S3'; override it to choose one",
        whole: "SILK2267 1:27: 'A3' inherits 'Load' from both 'S2' and 'S3'; override it to choose one",
        split: "");

    /// <summary>
    /// A member that a C# class implements explicitly is apart from one of another type that the class leaves out.
    /// </summary>
    [Fact]
    public Task ExplicitMemberOfDotNet_DoesNotConflict() => new SplitProgram(
        """
        public interface E { let Target: Int }
        public abstract class C : Hermit(), E
        """,
        """
        abstract class D : C(), IGreeter
        func Main() { }
        """).AssertSameAsync("");

    /// <summary>
    /// A default implements a member that the library leaves out, also below a class of another language.
    /// </summary>
    [Fact]
    public Task DefaultBelowAnotherLanguage_ImplementsAMemberLeftOut() => new SplitProgram(
        """
        public interface E { let Target: String }
        public interface J : E { override var Target: String get() = "J" }
        public abstract class C : Hermit(), E, IGreeter
        """,
        """
        class D : M(), J
        func Main() { let d: Any = D(); Print("${(d as IGreeter).Target} ${(d as E).Target}") }
        """)
    {
        Between = "public abstract class M : C()",
    }.AssertKnownBugAsync(
        620,
        expected: "hermit J\n",
        whole: "hermit J\n",
        split: "SILK2198 1:7: 'D' does not implement 'M.Target: String'");

    /// <summary>
    /// A use means the member of the class, not the unrelated one that the class leaves out.
    /// </summary>
    [Fact]
    public Task MemberLeftOutBesideAnUnrelatedOne_IsNotUsed() => new SplitProgram(
        """
        public interface B { func F(n: Int): String }
        public open class X { open func F(m: Int): Any = "X$m" }
        public abstract class C : X(), B
        """,
        """
        class G : C(), B { override func B.F(n: Int) = "G$n" }
        func Use(c: C): Any = c.F(n: 8)
        func Main() { Print(Use(G())) }
        """).AssertKnownBugAsync(
        657,
        expected: "SILK2047 2:27: 'X.F' has no parameter named 'n'",
        whole: "SILK2047 2:27: 'X.F' has no parameter named 'n'",
        split: "G8\n");

    /// <summary>
    /// A member that may return null does not implement one that never does.
    /// </summary>
    [Fact]
    public Task OverrideThatMayBeNull_DoesNotImplementOneThatIsNot() => new SplitProgram(
        """
        public interface I { func F(): String?; let P: String? }
        public abstract class Ab : I
        """,
        """
        class X : N(), M
        interface M : I { override func F(): String }
        func Main() { Print((X() as M).F().Length) }
        """)
    {
        Between = "public abstract class N : Ab() { override func F(): String? = null; override let P: String? = null }",
    }.AssertSameAsync("SILK2198 1:7: 'X' does not implement 'M.F(): String'");

    /// <summary>
    /// An explicit default implements the member that the class of the library leaves open.
    /// </summary>
    [Theory]
    [InlineData("String", "String?")]
    [InlineData("String?", "String")]
    public Task ExplicitDefaultBesideOneThatDiffersInNull_Runs(string own, string other) => new SplitProgram(
        $$"""
        public interface P { func F(x: {{own}}): String }
        public interface Q { func F(x: {{other}}): String }
        public abstract class C0 : P, Q { override func F(x: {{other}}): String = "C0" }
        """,
        $$"""
        interface I2 : P { override func P.F(x: {{own}}): String = "I2" }
        class C3 : C0(), I2
        func Main() { Print((C3() as P).F("a")) }
        """).AssertSameAsync("I2\n");

    /// <summary>
    /// Of several explicit defaults none comes before the others, although the class of the library leaves the member open.
    /// </summary>
    [Fact]
    public Task ExplicitDefaultsBesideOneThatDiffersInNull_AreAmbiguous() => new SplitProgram(
        """
        public interface P { func F(x: String): String }
        public interface Q { func F(x: String?): String }
        public abstract class C0 : P, Q { override func F(x: String?): String = "C0" }
        """,
        """
        class B : C0(), I2, I3
        interface I2 : P { override func P.F(x: String): String = "I2" }
        interface I3 : P { override func P.F(x: String): String = "I3" }
        func Main() { }
        """).AssertSameAsync("SILK2267 1:21: 'B' inherits 'F' from both 'I2' and 'I3'; implement it explicitly, as 'override func P.F'");

    /// <summary>
    /// Defaults compete, explicit or not, where the member of the .NET base class does not fit.
    /// </summary>
    [Theory]
    [InlineData("class A : H(), X, Y", "SILK2267 1:19: 'A' inherits 'Tag' from both 'X' and 'Y'; implement it explicitly, as 'override func ITagger.Tag'")]
    [InlineData("class A : H(), Y, X", "SILK2267 1:19: 'A' inherits 'Tag' from both 'Y' and 'X'; implement it explicitly, as 'override func ITagger.Tag'")]
    [InlineData("class A : H(), X, Z", "SILK2267 1:19: 'A' inherits 'Tag' from both 'X' and 'Z'; implement it explicitly, as 'override func ITagger.Tag'")]
    [InlineData("class A : H(), Z, X", "SILK2267 1:19: 'A' inherits 'Tag' from both 'Z' and 'X'; implement it explicitly, as 'override func ITagger.Tag'")]
    [InlineData("class A : H(), Z, W", "SILK2267 1:19: 'A' inherits 'Tag' from both 'Z' and 'W'; implement it explicitly, as 'override func ITagger.Tag'")]
    public Task DefaultsForAMemberThatTakesNull_AreAmbiguous(string declaration, string expected) => new SplitProgram(
        """
        public interface X : ITagger { override func ITagger.Tag(text: String?): String = "x" }
        public interface Y : ITagger { override func ITagger.Tag(text: String?): String = "y" }
        public interface Z : ITagger { override func Tag(text: String?): String = "z" }
        public interface W : ITagger { override func Tag(text: String?): String = "w" }
        public abstract class H : Tagger(), ITagger
        """,
        $"{declaration}\nfunc Main() {{ Print((A() as ITagger).Tag(null)) }}").AssertSameAsync(expected);

    /// <summary>
    /// A default conflicts with one that a class of the library already has.
    /// </summary>
    [Fact]
    public Task DefaultBesideThatOfAClassOfTheLibrary_IsAmbiguous() => new SplitProgram(
        """
        public interface X : ITagger { override func ITagger.Tag(text: String?): String = "x" }
        public interface Y : ITagger { override func ITagger.Tag(text: String?): String = "y" }
        public abstract class H : Tagger(), ITagger
        public abstract class G : H(), X
        """,
        """
        class A : G(), Y
        func Main() { Print((A() as ITagger).Tag(null)) }
        """).AssertKnownBugAsync(
        616,
        expected: "SILK2267 1:7: 'A' inherits 'Tag' from both 'Y' and 'X'; implement it explicitly, as 'override func ITagger.Tag'",
        whole: "SILK2267 1:7: 'A' inherits 'Tag' from both 'Y' and 'X'; implement it explicitly, as 'override func ITagger.Tag'",
        split: "x\n");

    /// <summary>
    /// A property that differs in null from one that a C# class implements explicitly is unrelated to it.
    /// </summary>
    [Fact]
    public Task SetterBesideAnExplicitMemberOfDotNet_IsUnrelated() => new SplitProgram(
        """
        public interface J : IGet { override var IGet.P: String? get() = "j" }
        """,
        """
        class D : ExGet(), J { var P: String = "d" }
        func Main() { let d = D(); Print((d as IGet).P ?? "null"); Print(d.P) }
        """)
    {
        OtherLanguage = """
        public interface IGet { let P: String? }
        public open class ExGet : IGet { override let IGet.P: String? = "x" }
        """,
    }.AssertKnownBugAsync(
        799,
        expected: "x\nd\n",
        whole: "SILK2223 1:28: 'P' must be marked 'override' because it implements 'IGet.P'",
        split: "SILK2223 1:28: 'P' must be marked 'override' because it implements 'IGet.P'");

    /// <summary>
    /// What a class of another language runs for an interface that only it has stays below an abstract class, although the interface has a body.
    /// </summary>
    [Theory]
    [InlineData("public abstract class H : K()", "class C : H() { override func F(): Any = \"c\"; override var N: Any get() = \"c\" }", "c c")]
    [InlineData("public abstract class H : K() { override func F(): Any = \"h\"; override var N: Any get() = \"h\" }", "class C : H()", "h h")]
    [InlineData("public abstract class H : K() { override func F(): Any = \"h\"; override var N: Any get() = \"h\" }", "class C : H() { override func F(): Any = \"c\"; override var N: Any get() = \"c\" }", "c c")]
    [InlineData("public abstract class H : K()", "class C : H()", "k k")]
    [InlineData("public abstract class H : X()", "open class C : H() { open func F(): Any = \"c\"; open var N: Any get() = \"c\" }", "x x")]
    [InlineData("public abstract class H : G()", "class C : H() { override var N: Any get() = \"c\" set(value) { }; func F(): Any = \"c\" }", "p c")]
    public Task ImplementationOfAnotherLanguage_StaysBelowAnAbstractClass(string library, string program, string expected)
        => new SplitProgram(library, $"{program}\nfunc Main() {{ let p = C() as P; Print(\"${{p.F()}} ${{p.N}}\") }}")
        {
            OtherLanguage = """
                public interface P { func F(): Any = "p"; var N: Any get() = "p" }
                public open class K : P { override func F(): Any = "k"; override var N: Any get() = "k" }
                public open class G : P { override var N: Any get() = "g" }
                public open class X : P { override func P.F(): Any = "x"; override var P.N: Any get() = "x" }
                """,
        }.AssertSameAsync($"{expected}\n");

    /// <summary>
    /// A C# method that takes no null leaves the member open, also where an abstract class lists the interface.
    /// </summary>
    [Fact]
    public Task ExplicitDefaultForAMemberThatTakesNull_Runs() => new SplitProgram(
        """
        public interface Takes : ITagger { override func ITagger.Tag(text: String?): String = "x" }
        public abstract class H : Tagger(), ITagger
        """,
        """
        class A : H(), Takes
        func Main() { Print((A() as ITagger).Tag(null)) }
        """).AssertSameAsync("x\n");

    /// <summary>
    /// An override of a C# method that takes no null does not replace the default for a member that does.
    /// </summary>
    [Fact]
    public Task OverrideThatTakesNoNull_DoesNotImplement() => new SplitProgram(
        """
        public interface MX : IFiler { override func IFiler.File(name: String?, number: Int): String = "mx" }
        public open class H : Filer(), MX
        """,
        """
        class A : H(), MX { override func File(name: String, number: Int): String = "a${name.Length}" }
        func Main() { Print((A() as IFiler).File(null, 1)) }
        """).AssertKnownBugAsync(
        811,
        expected: "mx\n",
        whole: "mx\n",
        split: "NullReferenceException");

    /// <summary>
    /// What a C# class runs for its interface comes before an explicit default, so an override of it needs the type of the interface.
    /// </summary>
    [Fact]
    public Task PropertyThatTakesNoNull_IsReportedBesideAnExplicitDefault() => new SplitProgram(
        """
        public interface J : IFiler { override var IFiler.Name: String?
            get() = "j"
            set(v) { } }
        """,
        """
        class D : Filer(), J { override var Name: String = "d" }
        func Main() { let d = D(); (d as IFiler).Name = null; Print(d.Name.Length) }
        """).AssertKnownBugAsync(
        1036,
        expected: "SILK2210 1:43: Property 'Name' must have type 'String?' like 'IFiler.Name', because it has a setter",
        whole: "1\n",
        split: "1\n");

    /// <summary>
    /// A property of C# without a setter, which hides one that has it, does not implement the property of the interface. The error names that one, and not the abstract one that the class of the library has for it.
    /// </summary>
    [Fact]
    public Task SetterThatIsHidden_IsMissingFromTheInterface() => new SplitProgram(
        """
        public interface IT { var Title: String }
        public abstract class K : SealedTape(), IT
        """,
        """
        class A : K()
        func Main() { let a: IT = A(); a.Title = "new"; Print(a.Title) }
        """).AssertKnownBugAsync(
        589,
        expected: "SILK2198 1:7: 'A' does not implement 'IT.Title: String'",
        whole: "SILK2198 1:7: 'A' does not implement 'IT.Title: String'",
        split: "SILK2198 1:7: 'A' does not implement 'K.Title: String'");
}
