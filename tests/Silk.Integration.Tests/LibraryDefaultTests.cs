using Silk.Compiler;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes and structs of another Silk assembly that have interfaces, whose members they inherit as those of the program do.
/// </summary>
public sealed class LibraryDefaultTests
{
    /// <summary>
    /// A class of the program overrides a default that its library base class inherits, without listing the interface again.
    /// </summary>
    [Fact]
    public Task Default_IsOverriddenBelowALibraryClass() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F() = "A"; func G() = "G" + F(); var P: Int get() = 1 set(v) { Print("A set $v") } }
        public open class C : A
        """,
        """
        interface B { func F(): String }
        class D : C(), B { override func F() = "D" }
        open class E : C() { override func F() = "E"; override var P: Int = 7 }
        class Below : E() { override func F() = "Below" + super.F() }
        class Plain : C()
        func Show(a: A) { a.P = 3; Print("${a.F()} ${a.G()} ${a.P}") }
        func Main() {
            Show(D())
            Show(E())
            Show(Below())
            Show(Plain())
            Print("${D().F()} ${E().P} ${Below().G()} ${(D() as B).F()}")
        }
        """,
        """
        A set 3
        D GD 1
        E GE 3
        BelowE GBelowE 3
        A set 3
        A GA 1
        D 7 GBelowE D

        """);

    /// <summary>
    /// The default members can be used on the classes and structs of the library, and on classes of the program that extend them.
    /// </summary>
    [Fact]
    public Task Default_IsUsedThroughTheTypesOfTheLibrary() => AssertRunsWithLibraryAsync(
        """
        public interface I {
            var P: Int
                get() = 1
                set(v) { Print("set $v") }
            func F() = "default"
            func F(n: Int, m: Int = 2) = "$n $m"
        }
        public struct R(let N: Int) : I
        public open class K : I { func Own() = F() }
        public class Below : K()
        """,
        """
        class C : K() { func Uses() = "${F()} ${self.F(3)} ${super.F()} $P ${super.P}" }
        func Main() {
            let r = R(1)
            r.P = 4
            K().P = 5
            C().P += 6
            Print("${r.P} ${r.F()} ${r.F(m: 3, n: 1)} ${r.N}")
            Print("${K().P} ${K().F()} ${K().F(7)} ${K().Own()} ${Below().F()} ${Below().P}")
            Print("${C().F()} ${C().Uses()}")
        }
        """,
        """
        set 4
        set 5
        set 7
        1 default 1 3 1
        1 default 7 2 default default 1
        default default 3 2 default 1 1

        """);

    /// <summary>
    /// Two interfaces of the library have a method and a property of one name. A call through an interface, class or
    /// struct that has both takes the method, and any other use the property, in every order of the interfaces.
    /// </summary>
    [Fact]
    public Task MethodAndPropertyOfOneName_AreBothUsed() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Int; func G(n: Int) = "A.G$n" }
        public interface B { let F: String; var G: Int get() = 1 set(v) { Print("G=$v") } }
        public interface J : A, B
        public interface K : B, A
        public interface L : K { override func F(): Int = 9; override var G: Int get() = 2 set(v) { Print("L.G=$v") } }
        public class C : J { override func F() = 1; override let B.F: String = "c" }
        public struct S(let N: Int) : L { override let B.F: String = "s" }
        """,
        """
        class D : K { override func A.F() = 2; override let F: String = "d" }
        func Use(j: J) { j.G = 5; Print("${j.F()} ${j.F} ${j.F.Length} ${j.G(3)} ${j.G}") }
        func Use(k: K) { k.G += 5; Print("${k.F()} ${k.F} ${k.F.Length} ${k.G(3)} ${k.G}") }
        func Main() {
            Use(C())
            Use(D())
            Use(S(1))
            C().G = 4
            Print("${C().F()} ${C().G} ${C().G(1)} ${S(1).F()} ${S(1).G} ${S(1).G(2)} ${D().F} ${D().G(4)}")
        }
        """,
        """
        G=5
        1 c 1 A.G3 1
        G=6
        2 d 1 A.G3 1
        L.G=7
        9 s 1 A.G3 2
        G=4
        1 1 A.G1 9 2 A.G2 d A.G4

        """);

    /// <summary>
    /// An explicit implementation that a class of the library declares keeps running beside an unrelated member of a class of the
    /// program, unless that one is an <c>override</c> in a class that lists the interface again.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationInAClass_CountsAsOneOfTheProgram() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any = "A"; var P: Any get() = "AP" set(v) { Print("A.P=$v") }; func G() = "G" }
        public interface M : A { override func F(): String = "M" }
        public interface B { func F(): Any = "B" }
        public open class C : A { override func A.F(): String = "C"; override var A.P: Any get() = "CP" set(v) { Print("C.P=$v") } }
        public open class Two : A, B { override func B.F() = "Two" }
        public abstract class Base : A
        public open class Mid : C() { open func F(): Any = "Mid"; open var P: Any = "MidP" }
        public open class Below : Mid(), A
        public open class Again : C(), A { override func F(): Any = "Again" }
        public struct S(let N: Int) : A { override func A.F() = "S" }
        """,
        """
        open class E : C() { open func F(): Any = "E"; open var P: Int = 7; override func G() = "EG" }
        class G : E(), A
        class H : C(), A { let F: Int = 1; let P: Int = 2 }
        class I : C(), A { func F(): Int = 8 }
        class J : C(), M { override var A.P: Any get() = 1 set(v) { } }
        class K : Two(), A, B
        class L : Below() { override func F(): Any = "L"; override func G() = "LG" }
        class N : Below(), A { override func F(): Any = "N" }
        class O : Again() { override func F(): Any = "O" }
        class Q : Again(), A { override func A.F(): Any = "Q" }
        class R : Base() { override func F(): String = "R" }
        func Show(a: A) { a.P = 3; Print("${a.F()} ${a.P} ${a.G()}") }
        func Main() {
            Show(E()); Show(G()); Show(H()); Show(I()); Show(K()); Show(L()); Show(N()); Show(O()); Show(Q()); Show(R())
            Show(C()); Show(Mid()); Show(Below()); Show(S(1))
            Print("${E().F()} ${E().P} ${H().F} ${H().P} ${I().F()} ${K().F()} ${(K() as B).F()} ${Two().F()} ${L().F()} ${Mid().F()} ${S(1).G()}")
            let m: M = J()
            Print(m.F().Length)
        }
        """,
        """
        C.P=3
        C CP EG
        C.P=3
        C CP EG
        C.P=3
        C CP G
        C.P=3
        C CP G
        A.P=3
        A AP G
        C.P=3
        C CP LG
        C.P=3
        N CP G
        C.P=3
        O CP G
        C.P=3
        Q CP G
        A.P=3
        R AP G
        C.P=3
        C CP G
        C.P=3
        C CP G
        C.P=3
        C CP G
        A.P=3
        S AP G
        E 7 1 2 8 A Two A L Mid G
        1

        """);

    /// <summary>
    /// Neither a member without <c>override</c> nor one of the other kind replaces an explicit implementation of the library,
    /// also when an interface of the program joins its interface with another one, or an <c>internal</c> one is between.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationInAClass_IsReplacedOnlyByAnOverride() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any = "A" }
        public interface J : A { override func A.F() = "J" }
        public interface B { func F(): Any = "B" }
        public interface P { let X: Int }
        public open class BO : J { override func A.F() = "BO" }
        public abstract class AB : J
        public abstract class AX : P { override let P.X: Int = 6 }
        public open class C : A { override func A.F() = "C" }
        internal interface H : A { override func F(): Any }
        public open class Own { protected open func F(): Any = 2 }
        public abstract class OfHidden : Own(), H
        public open class C6 : AB() { open func F(): Any = "C6" }
        """,
        """
        open class C8 : BO() { open func F(): Any = "C8" }
        class C9 : C8(), A
        interface J2 : J { override func A.F() = "J2" }
        open class C2 : AB() { open func F(): Any = "C2" }
        class C3 : C2(), J2
        open class X2 : AX() { open func get_X() = 9 }
        class X4 : X2(), P
        interface Joined : A, B { override func B.F() = "Joined" }
        class X : C(), Joined
        class Listed : OfHidden(), A { override func A.F(): Any = 5 }
        class C7 : C6(), J2
        func Main() {
            Print("${(C9() as A).F()} ${(C3() as A).F()} ${(X4() as P).X}")
            Print("${(X() as A).F()} ${(X() as B).F()} ${(Listed() as A).F()} ${(C7() as A).F()}")
        }
        """,
        """
        BO J2 6
        C Joined 5 J2

        """);

    /// <summary>
    /// An interface of the library that inherits an explicit implementation from one with the same name is told apart from it, as in one
    /// program.
    /// </summary>
    [Fact]
    public void ExplicitImplementationInALibraryInterfaceOfTheSameName_IsNamedInFull()
    {
        const string Library = """
            public interface A { func F(): Int }
            public open class Outer { public interface K : A { override func A.F() = 1 } }
            public interface K : Outer.K
            """;
        AssertDiagnosticsAsInOneProgram(Library, "func Use(k: K) { k.F() }", "SILK2315 1:20: 'Outer.K' implements 'A.F' only for 'A'; convert it to 'A' first");
    }

    /// <summary>
    /// A wrong use of what a type of the library has from its interfaces is reported as in one program.
    /// </summary>
    [Theory]
    [InlineData(
        "class X : K() { func F() = 1; let P: Int = 2 }",
        "SILK2122 1:22: 'F' must be marked 'override' because it overrides 'A.F'",
        "SILK2122 1:35: 'P' must be marked 'override' because it overrides 'A.P'")]
    [InlineData(
        "class X : K() { override func F() = \"\" }",
        "SILK2126 1:31: 'F' returns 'String', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("class X : K() { override func F(n: Int) = 1 }", "SILK2125 1:31: 'F(Int)' overrides nothing; 'A' declares 'F()'")]
    [InlineData("class X : K() { override func G() = 1 }", "SILK2124 1:31: 'G' overrides nothing; no base type of 'X' has a member named 'G'")]
    [InlineData(
        "func Use() { E().F(); E().P; S(1).F() }",
        "SILK2315 1:18: 'E' implements 'A.F' only for 'A'; convert it to 'A' first",
        "SILK2315 1:27: 'E' implements 'A.P' only for 'A'; convert it to 'A' first",
        "SILK2315 1:35: 'S' implements 'A.F' only for 'A'; convert it to 'A' first")]
    [InlineData(
        "func Use(b: Both) { b.F(); b.P }",
        "SILK2315 1:23: 'Both' implements 'F' only for 'A' and 'V'; convert it to 'A' or 'V' first",
        "SILK2315 1:30: 'Both' implements 'P' only for 'A' and 'V'; convert it to 'A' or 'V' first")]
    [InlineData(
        "class X : E() { func Use() { F(); super.F(); self.P } }",
        "SILK2315 1:30: 'E' implements 'A.F' only for 'A'; convert 'self' to 'A' first",
        "SILK2315 1:41: 'E' implements 'A.F' only for 'A'; convert 'self' to 'A' first",
        "SILK2315 1:51: 'E' implements 'A.P' only for 'A'; convert it to 'A' first")]
    [InlineData("class X : E(), A { func Use() { F() } }", "SILK2315 1:33: 'E' implements 'A.F' only for 'A'; convert 'self' to 'A' first")]
    [InlineData("open class X : E(), A; class Y : X() { override func F() = 1 }", "SILK2319 1:54: 'F' overrides nothing; 'E' implements 'A.F' explicitly")]
    [InlineData(
        "func Use() { let c = Changes(1); c.Twice(); c.Up(); c.W = 2 }",
        "SILK2285 1:36: Calling the default 'Steps.Twice' would change a copy of 'Changes', because its 'Up' is 'mutating'; convert it to 'Steps' first and use that value",
        "SILK2105 1:47: Cannot call 'mutating' method 'Changes.Up' because 'c' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2285 1:55: Calling the default 'Steps.W' would change a copy of 'Changes', because its 'Up' is 'mutating'; convert it to 'Steps' first and use that value")]
    [InlineData("class X : K(), L", "SILK2267 1:16: 'X' inherits 'F' from both 'A' and 'L'; override it to choose one")]
    [InlineData("func Use(t: Two) { t.Same }", "SILK2227 1:22: 'Same' is ambiguous between 'One.Same' and 'Other.Same'; convert the value to one of these interfaces first")]
    public void WrongUse_IsReportedAsInOneProgram(string program, params string[] errors)
    {
        const string Library = """
            public interface A { func F(): Int = 1; var P: Int get() = 2 }
            public interface L { func F(): Int = 3 }
            public open class K : A
            public open class E : A { override func A.F() = 4; override let A.P: Int = 5 }
            public struct S(let N: Int) : A { override func A.F() = 6 }
            public interface V { func F(): Int; let P: Int }
            public class Both : A, V { override func A.F() = 4; override func V.F() = 6; override let A.P: Int = 5; override let V.P: Int = 7 }
            public interface One { let Same: One }
            public interface Other { let Same: Other }
            public abstract class Two : One, Other
            public interface Steps { func Up(); func Twice() { Up(); Up() }; var W: Int get() = 1 set(value) { Up() } }
            public struct Changes(var N: Int) : Steps { override mutating func Up() { N += 1 } }
            """;
        AssertDiagnosticsAsInOneProgram(Library, program, errors);
    }

    /// <summary>
    /// An abstract member of the library has nothing to run on <c>super</c>, whether the program reads or assigns it, and also if
    /// it has no setter or the program uses it in a struct that changes itself.
    /// </summary>
    [Theory]
    [InlineData(
        "class C : K() { override let P = 1; override var Q = 1; func T() { super.P = 2; super.P += 1; super.P++ } }",
        "SILK2234 1:74: Cannot call 'I.P' with 'super' because it is abstract",
        "SILK2234 1:87: Cannot call 'I.P' with 'super' because it is abstract",
        "SILK2234 1:101: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData(
        "class C : I { override let P = 1; override var Q = 1; func T() { super.P = 2; super<I>.P = 2 } }",
        "SILK2234 1:72: Cannot call 'I.P' with 'super' because it is abstract",
        "SILK2234 1:88: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData("interface X : I { func T() { super.P = 2 } }", "SILK2234 1:36: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData("class C : L() { override let P = 1; func T() { super.P = 2 } }", "SILK2234 1:54: Cannot call 'L.P' with 'super' because it is abstract")]
    [InlineData(
        "abstract class C : D() { func T() { super.P = 2; super.Q = 2 } }",
        "SILK2085 1:43: Cannot assign to 'J.P' because it has no setter",
        "SILK2234 1:56: Cannot call 'I.Q' with 'super' because it is abstract")]
    [InlineData(
        "struct S(var N: Int) : I { override let P = 1; override var Q: Int get() = super.Q mutating set(v) { N = super.P; super.Q = v; super.P = v } }",
        "SILK2234 1:82: Cannot call 'I.Q' with 'super' because it is abstract",
        "SILK2234 1:112: Cannot call 'I.P' with 'super' because it is abstract",
        "SILK2234 1:121: Cannot call 'I.Q' with 'super' because it is abstract",
        "SILK2234 1:134: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData(
        "struct S(var N: Int) : J { override var Q: Int get() = super.P mutating set(v) { N = v } }",
        "SILK2285 1:62: Calling the default 'J.P' would change a copy of 'S', because its 'Q' is 'mutating'; convert 'self' to 'J' first and use that value")]
    public void AbstractPropertyOnSuper_IsReportedAsInOneProgram(string program, params string[] errors)
        => AssertDiagnosticsAsInOneProgram(
            """
            public interface I { let P: Int; var Q: Int }
            public interface J : I { override var P: Int get() = 1 }
            public abstract class K : I
            public abstract class L { abstract let P: Int }
            public abstract class D : J
            """,
            program,
            errors);

    /// <summary>
    /// An override does not declare the default values that it has, so the error names the member that does.
    /// </summary>
    [Theory]
    [InlineData("class E : D(), B", "1:16", "A")]
    [InlineData("class E : D(), B { override func F(a: Int): Any = 1 }", "1:34", "A")]
    [InlineData("open class M : D() { override func F(a: Int) = \"\" }; class E : M(), B", "1:69", "A")]
    [InlineData("class E : Below(), A, B", "1:23", "A")]
    [InlineData("class E : Abstract(), B { override func F(a: Int): Any = 1 }", "1:41", "A")]
    [InlineData("class E : Later(), B", "1:20", "A")]
    [InlineData("class E : Narrower(), B", "1:23", "Declares")]
    [InlineData("class E : Apart(), B", "1:20", "Apart")]
    [InlineData("class E : D(), A, B { override func A.F(a: Int): Any = 2 }", "1:19", "A")]
    [InlineData("open class M : D(), A { override func A.F(a: Int): Any = 2 }; class E : M(), B", "1:78", "A")]
    [InlineData("class E : Again(), B", "1:20", "A")]
    [InlineData("class E : BelowAgain(), B", "1:25", "A")]
    [InlineData("class O : Outer() { class E : Outer.Uses(), B }", "1:45", "N")]
    public void DefaultValuesOfALibraryAndAnInterface_NameTheirDeclarations(string program, string position, string declaring)
        => AssertDiagnosticsAsInOneProgram(
            """
            public interface A { func F(a: Int = 1): Any }
            public interface Between : A { override func F(a: Int): Any }
            public open class D : Between { override func F(a: Int): Any = 1 }
            public open class Below : D() { override func F(a: Int): String = "" }
            public abstract class Abstract : A { abstract override func F(a: Int): Any }
            public open class Plain { open func F(a: Int): Any = 1 }
            public open class Later : Plain(), A { override func F(a: Int): Any = 2 }
            public open class Declares { open func F(a: Int = 1): Any = 1 }
            public open class Narrower : Declares() { override func F(a: Int): String = "" }
            public open class Apart : A { override func A.F(a: Int): Any = 1; open func F(a: Int = 3): Any = 1 }
            public open class Again : D(), A { override func A.F(a: Int): Any = 2 }
            public open class BelowAgain : Again() { override func F(a: Int): Any = 3 }
            public open class Outer {
                protected interface N { func F(a: Int = 1): Any }
                public open class Uses : N { override func F(a: Int): Any = 1 }
            }
            """,
            $"{program}; interface B {{ func F(a: Int = 2): Any }}",
            $"SILK2268 {position}: 'F' takes default values from both '{declaring}.F' and 'B.F'; only one of them may declare defaults");

    /// <summary>
    /// A setter between an override and the method that it overrides is not what declares the default values.
    /// </summary>
    [Fact]
    public void DefaultValuesOfALibraryMethodNamedLikeAnAccessor_NameItsDeclaration()
        => AssertDiagnosticsAsInOneProgram(
            """
            public open class A { open func set_P(v: Int = 1) { } }
            public open class B : A() { open var P: Int = 5 }
            public open class C : B() { override func set_P(v: Int) { } }
            """,
            "class D : C(), J; interface J { func set_P(v: Int = 2) }",
            "SILK2268 1:16: 'set_P' takes default values from both 'A.set_P' and 'J.set_P'; only one of them may declare defaults");

    /// <summary>
    /// A class of the library that implements the interface explicitly does not repeat its default values, so those of a member of
    /// the class are others, also where a class of the program is between them.
    /// </summary>
    [Theory]
    [InlineData("class E : D(), A { override func F(a: Int): Int = a }", "1:34", "D")]
    [InlineData("class E : Below(), A { override func F(a: Int): Int = a }", "1:38", "D")]
    [InlineData("class E : Later(), A { override func F(a: Int): Int = a }", "1:38", "Declares")]
    [InlineData("open class M : D(); class E : M(), A { override func F(a: Int): Int = a }", "1:54", "D")]
    [InlineData("open class M : Bare() { open func F(a: Int = 3): Int = 1 }; class E : M(), A { override func F(a: Int): Int = a }", "1:94", "M")]
    public void DefaultValuesBesideAnExplicitImplementationOfALibrary_AreAnError(string program, string position, string declaring)
        => AssertDiagnosticsAsInOneProgram(
            """
            public interface A { func F(a: Int = 1): Int }
            public open class D : A { override func A.F(a: Int): Int = 2; open func F(a: Int = 3): Int = 1 }
            public open class Below : D() { override func F(a: Int): Int = 4 }
            public open class Declares { open func F(a: Int = 3): Int = 1 }
            public open class Later : Declares(), A { override func A.F(a: Int): Int = 2 }
            public open class Bare : A { override func A.F(a: Int): Int = 2 }
            """,
            program,
            $"SILK2268 {position}: 'F' takes default values from both '{declaring}.F' and 'A.F'; only one of them may declare defaults");

    /// <summary>
    /// The default values that a class of the library has from the interface are the same ones, also if it implements the
    /// interface explicitly somewhere.
    /// </summary>
    [Fact]
    public Task DefaultValuesThatALibraryClassHasFromTheInterface_AreThoseOfTheInterface() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(a: Int = 1): Int }
        public open class D : A { override func F(a: Int): Int = 0 }
        public open class Below : D() { override func F(a: Int): Int = 0 }
        public open class Explicit : D(), A { override func A.F(a: Int): Int = 0 }
        public open class Bare : A { override func A.F(a: Int): Int = 0; open func F(a: Int): Int = 0 }
        public open class Again : Bare(), A { override func F(a: Int): Int = 0 }
        """,
        """
        class V : D(), A { override func F(a: Int): Int = a }
        class W : Below(), A { override func F(a: Int): Int = a }
        class X : Explicit(), A { override func F(a: Int): Int = a }
        class Y : Bare(), A { override func F(a: Int): Int = a }
        class Z : Again(), A { override func F(a: Int): Int = a }
        func Main() {
            Print("${V().F()} ${W().F()} ${X().F()} ${Y().F()} ${Z().F()}")
            Print("${(V() as A).F()} ${(W() as A).F()} ${(X() as A).F()} ${(Y() as A).F()} ${(Z() as A).F()}")
        }
        """,
        "1 1 1 1 1\n1 1 1 1 1\n");

    // 'L' overrides 'X.F' only, so the explicit implementation of 'A.F' in 'K' stays.
    private const string LibraryThatKeepsAnExplicitImplementation = """
        public interface A { func F(a: Int = 1): Int }
        public interface X : A { override func A.F(a: Int): Int = 3; func F(a: Int = 9): Int }
        public open class K : A, X { override func F(a: Int): Int = 2; override func A.F(a: Int): Int = 52 }
        public open class L : K() { override func F(a: Int): Int = 4 }
        """;

    /// <summary>
    /// A class of the library that overrides a method of one interface does not implement again what its base class implements
    /// explicitly for an interface that this one extends. Neither does a class of the program below it.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationInALibrary_StaysBelowAnOverrideForAnotherInterface() => AssertRunsWithLibraryAsync(
        LibraryThatKeepsAnExplicitImplementation,
        """
        class P : L() { override func F(a: Int): Int = a }
        func Main() { Print("${L().F()} ${(L() as A).F()} ${P().F()} ${(P() as A).F()}") }
        """,
        "4 52 9 52\n");

    /// <summary>
    /// The default values of the two interfaces are not together in a class of the program below that library, so those of a
    /// third one are reported.
    /// </summary>
    [Fact]
    public void DefaultValuesBelowAnExplicitImplementationOfALibrary_AreReportedWithThoseOfAnotherInterface()
        => AssertDiagnosticsAsInOneProgram(
            LibraryThatKeepsAnExplicitImplementation,
            "open class P : L(), A; class R : P(), Q { override func F(a: Int): Int = 7 }; class S : P(), Q; interface Q { func F(a: Int = 8): Int }",
            "SILK2268 1:57: 'F' takes default values from both 'X.F' and 'Q.F'; only one of them may declare defaults",
            "SILK2268 1:94: 'F' takes default values from both 'X.F' and 'Q.F'; only one of them may declare defaults");

    /// <summary>
    /// The default values of a class of the library stay its own where a class of the program implements the interface again that
    /// the library implements explicitly. A class below is not reported again.
    /// </summary>
    [Fact]
    public void DefaultValuesOfALibraryClassWithTheInterfaceAgain_NameTheClass()
        => AssertDiagnosticsAsInOneProgram(
            """
            public interface A { func F(a: Int = 1): Int }
            public open class D : A { override func A.F(a: Int): Int = 2; open func F(a: Int = 3): Int = 1 }
            """,
            "open class M : D(), A { override func F(a: Int): Int = 9 }; class E : M(), B; interface B { func F(a: Int = 2): Int }",
            "SILK2268 1:39: 'F' takes default values from both 'D.F' and 'A.F'; only one of them may declare defaults");

    /// <summary>
    /// A method of C# declares its own default values, also if it overrides or implements another one that has some.
    /// </summary>
    [Fact]
    public void DefaultValuesOfALibraryBelowACSharpClass_NameThatClass()
    {
        const string Library = """
            public open class Overrides : Radio() { override func Stop(delay: Int): String = "" }
            public open class Implements : Service() { override func Serve(count: Int): String = "" }
            """;
        const string Program = """
            import System
            class C : Overrides(), IStop
            class D : Implements(), IServe
            interface IStop { func Stop(delay: Int = 1): String }
            interface IServe { func Serve(count: Int = 1): String }
            func Main() { }
            """;
        string[] errors =
        [
            "SILK2268 2:24: 'Stop' takes default values from both 'Radio.Stop' and 'IStop.Stop'; only one of them may declare defaults",
            "SILK2268 3:25: 'Serve' takes default values from both 'Service.Serve' and 'IServe.Serve'; only one of them may declare defaults",
        ];
        AssertDiagnostics(TestReferences.WithLibrary, $"{Program}\n{Library}", errors);
        using var library = new SilkLibrary("Lib", $"import System\n{Library}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        AssertDiagnostics(library.Options, Program, errors);
    }

    /// <summary>
    /// The default values of a C# class come before those of the interfaces that it has, not of one that only a class of the
    /// library below it has. Those of an interface never do.
    /// </summary>
    [Fact]
    public void DefaultValuesOfALibraryBelowACSharpClassAndOfAnInterface_AreAnErrorUnlessThatClassHasIt()
    {
        const string Library = """
            public open class Has : Service()
            public open class Lacks : Server(), IService { override func IService.Serve(count: Int): String = "" }
            """;
        const string Program = """
            import System
            class C : Has(), IService { override func Serve(count: Int): String = "" }
            class D : Lacks(), IService { override func Serve(count: Int): String = "" }
            interface IServing { func Serve(count: Int = 4): String }
            open class M : PlainService(), IServing { override func Serve(count: Int): String = "" }
            class E : M(), IService { override func Serve(count: Int): String = "" }
            func Main() { }
            """;
        string[] errors =
        [
            "SILK2268 3:45: 'Serve' takes default values from both 'Server.Serve' and 'IService.Serve'; only one of them may declare defaults",
            "SILK2268 6:41: 'Serve' takes default values from both 'IServing.Serve' and 'IService.Serve'; only one of them may declare defaults",
        ];
        AssertDiagnostics(TestReferences.WithLibrary, $"{Program}\n{Library}", errors);
        using var library = new SilkLibrary("Lib", $"import System\n{Library}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        AssertDiagnostics(library.Options, Program, errors);
    }

    [Fact]
    public async Task ChangeOfALibraryStructInAnExplicitProperty_IsAdvisedThroughALocal()
    {
        using var library = new SilkLibrary("Lib", "public struct Q(var X: Int) { mutating func Up() { X += 1 } }; public struct R(var In: Q)\nfunc Main() { }");
        const string Types = "interface A { let H: R }; interface B { var H: R }; struct S : A, B { override let A.H: R = R(Q(1)); override var B.H: R = R(Q(2)) }\n";
        AssertDiagnostics(library.Options, $"{Types}func Main() {{ let s = S(); s.H.In.Up() }}",
            "SILK2315 2:30: 'S' implements 'H' only for 'A' and 'B'; convert it to 'B' first and use that value");
        await ProgramRunner.AssertRunsAsync($"{Types}func Main() {{ let s = S(); let b: B = s; b.H.In.Up(); Print(b.H.In.X) }}", "3\n", library.Options);
    }

    /// <summary>
    /// A property whose body only a hidden interface of the library has is not abstract on <c>super</c>, and one whose body such
    /// an interface takes away is.
    /// </summary>
    [Fact]
    public void SetterlessPropertyOfAHiddenInterfaceOnSuper_IsReported()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            public interface I { let P: Any }
            internal interface HasBody : I { override var P: Any get() = 1 }
            public abstract class K : HasBody
            public interface J { var P: Any get() = 1 }
            internal interface HasNone : J { override let P: Any }
            public abstract class L : HasNone
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            """
            class C : K() { func T() { super.P = 2 } }
            abstract class D : L() { func T() { super.P = 2 } }
            func Main() { }
            """,
            "SILK2085 1:34: Cannot assign to 'I.P' because it has no setter",
            "SILK2234 2:43: Cannot call 'J.P' with 'super' because it is abstract");
    }

    /// <summary>
    /// A program cannot use an <c>internal</c> interface of the library, or a nested <c>protected</c> one outside of the subclasses
    /// of the type around it, so for it the default values are those of the class.
    /// </summary>
    [Fact]
    public void DefaultValuesOfAHiddenInterface_NameTheClass()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            internal interface A { func F(a: Int = 1): Int }
            public open class D : A { override func F(a: Int): Int = 1 }
            public open class Plain { open func F(a: Int): Int = 1 }
            public open class Later : Plain(), A { override func F(a: Int): Int = 2 }
            public open class Outer {
                protected interface N { func F(a: Int = 1): Int }
                public open class Uses : N { override func F(a: Int): Int = 1 }
            }
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            "class E : D(), B; class G : Later(), B; class H : Outer.Uses(), B; interface B { func F(a: Int = 2): Int }; func Main() { }",
            "SILK2268 1:16: 'F' takes default values from both 'D.F' and 'B.F'; only one of them may declare defaults",
            "SILK2268 1:38: 'F' takes default values from both 'Later.F' and 'B.F'; only one of them may declare defaults",
            "SILK2268 1:65: 'F' takes default values from both 'Uses.F' and 'B.F'; only one of them may declare defaults");
    }

    /// <summary>
    /// As in C#, a class or struct of C# does not inherit the defaults of its interfaces: they are used through
    /// the interface. Neither does a class below it, also one of a Silk library, until one lists the interface.
    /// </summary>
    [Fact]
    public async Task DefaultOfACSharpType_IsUsedOnlyThroughTheInterface()
    {
        const string Library = """
            import System
            public open class Below : Unmixed()
            public open class Lists : Unmixed(), IMixer
            """;
        const string Wrong = """
            import System
            class C : Below() { override var Gain: Int = 3 }
            func Main() {
                Unmixed().Gain
                UnmixedValue().Gain
                Below().Gain
                Print(Lists().Gain)
            }
            """;
        const string Right = """
            import System
            open class C : Below() { open var Gain: Int = 3 }
            class D : Below(), IMixer { override var Gain: Int = 4 }
            class E : Lists() { override var Gain: Int = 5 }
            func Main() {
                Print("${(Unmixed() as IMixer).Gain} ${(UnmixedValue() as IMixer).Gain} ${(Below() as IMixer).Gain} ${Lists().Gain}")
                Print("${(C() as IMixer).Gain} ${(D() as IMixer).Gain} ${(E() as IMixer).Gain}")
            }
            """;
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        AssertDiagnostics(
            library.Options,
            Wrong,
            "SILK2311 2:34: 'C' does not list 'IMixer', so it cannot implement 'IMixer.Gain'",
            "SILK2065 4:15: The type 'Unmixed' has no member named 'Gain'",
            "SILK2065 5:20: The type 'UnmixedValue' has no member named 'Gain'",
            "SILK2065 6:13: The type 'Below' has no member named 'Gain'");
        await AssertRunsAsync(Right, "1 1 1 1\n1 4 5\n", library.Options);
    }

    /// <summary>
    /// The interfaces of a C# library can have a method and a property of one name, too. A <c>new</c> method of C#
    /// hides the property instead.
    /// </summary>
    [Fact]
    public async Task MethodAndPropertyOfOneName_AreBothUsedInCSharpInterfaces()
    {
        await AssertRunsAsync(
            """
            import System
            class D : ITalliesBoth { override func ITallies.Count(by: Int) = by + 5; override let Count: String = "own" }
            func Use(both: ITalliesBoth) { Print("${both.Count()} ${both.Count(by: 4)} ${both.Count} ${both.Count.Length}") }
            func Main() {
                Use(Tallier())
                Use(D())
                let anew: ITalliesAnew = Tallier()
                Print("${anew.Count()} ${(anew as ITallied).Count}")
            }
            """,
            "1 4 property 8\n6 9 own 3\n20 property\n",
            TestReferences.WithLibrary);
        AssertDiagnostics(
            TestReferences.WithLibrary,
            "import System; func Use(anew: ITalliesAnew) { Print(anew.Count) }; func Main() { }",
            "SILK2084 1:58: 'ITalliesAnew.Count' is a method and must be called");
    }

    /// <summary>
    /// One call changes fields of a property and of the interface property that a class of the library implements explicitly. The
    /// two are not one, so the changes stay apart. If an interface of the program joins the interface with
    /// another one, the types do not tell, and the call is rejected as in one program.
    /// </summary>
    [Fact]
    public async Task FieldsOfAPropertyAndOfAnExplicitOneInTheLibrary_StayApart()
    {
        const string Library = """
            import System
            public interface I { var P: Area }
            public open class Base : I { override var I.P: Area = Area() }
            """;
        await AssertRunsWithLibraryAsync(
            Library,
            """
            class A : Base() { var P: Area = Area() }
            class B : Base(), I { override var P: Area = Area() }
            func Fill(a: A, i: I) {
                ByReference.GetBoth(&a.P.X, &i.P.Y)
                ByReference.GetThree(&i.P.X, &a.P.Y, &a.P.Center.X)
            }
            func Fill(b: B, i: I) { ByReference.GetBoth(&b.P.X, &i.P.Y) }
            func Main() {
                let a = A()
                Fill(a, a)
                let b = B()
                Fill(b, b)
                Print("${a.P} | ${(a as I).P} | ${b.P}")
            }
            """,
            "1 2 3 0 | 1 2 0 0 | 1 2 0 0\n",
            TestReferences.WithLibrary);

        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        AssertDiagnostics(
            library.Options,
            """
            import System
            interface K { var P: Area }
            interface J : I, K { override var P: Area }
            open class Middle : Base(), J
            class A : Middle() { var P: Area = Area() }
            func Fill(a: A, k: K) { ByReference.GetBoth(&a.P.X, &k.P.Y) }
            func Main() { }
            """,
            "SILK2015 6:54: Changing property 'P' through both 'A' and 'K' in one call is not yet supported by the compiler");
    }

    /// <summary>
    /// A class of the library implements the interface with a method that another one hides. A call of the hiding one does not
    /// get the default value of the interface.
    /// </summary>
    [Fact]
    public void HidingMethodOfTheBaseClass_HasNoDefaultValueOfTheInterface()
    {
        using var library = new SilkLibrary(
            "Lib",
            "import System; public interface Own { func Echo(value: Int = 7): String }; public class A : MuteLoop(), Own; func Main() { }",
            TestReferences.WithLibrary);
        AssertDiagnostics(library.Options, "func Main() { A().Echo() }", "SILK2055 1:19: No overload of 'MuteLoop.Echo' accepts these arguments");
    }

    /// <summary>
    /// A class of the library extends one of C# that has the interface. Its bridge, which keeps the default running beside an
    /// unrelated property, does not mean that it lists the interface. One that lists it inherits the default.
    /// </summary>
    [Fact]
    public Task DefaultBelowAnAbstractClassOfCSharp_IsInheritedFromWhereTheInterfaceIsListed() => AssertRunsWithLibraryAsync(
        """
        public abstract class Unrelated : UnmixedBase() { open var Gain: Int = 5 }
        public abstract class Listed : UnmixedBase(), IMixer
        """,
        """
        class A : Unrelated()
        class B : Unrelated() { override var Gain: Int = 6 }
        class C : Unrelated(), IMixer { override var Gain: Int = 7 }
        class D : Listed()
        class E : Listed() { override var Gain: Int = 8 }
        func Show(mixer: IMixer) { mixer.Gain = 3; Print(mixer.Gain) }
        func Main() {
            Show(A()); Show(B()); Show(C()); Show(D()); Show(E())
            Print("${A().Gain} ${B().Gain} ${D().Gain}")
        }
        """,
        """
        gain 3
        1
        gain 3
        1
        3
        gain 3
        1
        3
        5 6 1

        """,
        TestReferences.WithLibrary);

    /// <summary>
    /// A chain of two libraries: each adds an interface or overrides a default of the one before, and <c>super</c> runs what the
    /// closest one has.
    /// </summary>
    [Fact]
    public Task DefaultsOfSeveralLibraries_AreInheritedAndOverridden() => AssertRunsWithLibrariesAsync(
        [
            "public interface A { func F() = \"A\"; func G(): String }; public abstract class K : A",
            """
            public abstract class L : K() { override func F() = "L" + super.F() }
            public interface M : A { override func G() = "M" }
            public open class N : L(), M
            """,
        ],
        """
        class C : N() { override func G() = super.G() + "C" }
        class D : L() { override func G() = "D" }
        func Show(a: A) { Print(a.F() + a.G()) }
        func Main() { Show(N()); Show(C()); Show(D()); Print(C().F() + N().G()) }
        """,
        """
        LAM
        LAMC
        LAD
        LAM

        """);

    /// <summary>
    /// A class that implements one of two members again leaves the other to the interface which implements that explicitly, also
    /// if the library class between lists both interfaces.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationInAnInterface_StaysBesideOneOfTheClass() => AssertRunsWithLibraryAsync(
        """
        public interface VM
        public interface ZI : VM { func G(): Int }
        public interface ZQ { func G(): Int }
        public interface ZD : ZI { override func ZI.G(): Int = 1 }
        public abstract class Base : ZI, ZQ
        public open class Mid : Base(), ZD, ZQ { override func ZQ.G(): Int = 3 }
        """,
        """
        open class C : Mid(), ZQ { override func ZQ.G(): Int = 5 }
        func Main() { Print("${(Mid() as ZI).G()} ${(Mid() as ZQ).G()} ${(C() as ZI).G()} ${(C() as ZQ).G()}") }
        """,
        "1 3 1 5\n");

    /// <summary>
    /// A struct of the library that no member changes can use every default, also a setter on one that is in a <c>let</c>.
    /// </summary>
    [Fact]
    public Task DefaultSetterOfAReadOnlyStruct_CanBeUsedOnALet() => AssertRunsWithLibraryAsync(
        """
        public class Box { var N: Int = 0 }
        public interface Holds { func Get(): Int; func Set(n: Int); var V: Int get() = Get() set(v) { Set(v) } }
        public struct Holder(let Box: Box) : Holds { override func Get() = Box.N; override func Set(n: Int) { Box.N = n } }
        """,
        "func Main() { let h = Holder(Box()); h.V += 10; h.V++; Print(\"${h.V} ${Holder(h.Box).V}\") }",
        "11 11\n");

    private const string LibraryWithHiddenInterfaces = """
        public interface A { func F(): Any = "A"; var P: Any get() = "AP" set(v) { Print("A.P=$v") }; func Up() { } }
        internal interface Hidden : A {
            override func F(): String { Changes(); return "H" }
            override var P: Any get() = "HP" set(v) { Print("H.P=$v") }
            func Changes() { }
            func Own() = "own"
            var Mine: Int get() = 1
        }
        internal interface Explicit : A { override func A.F() = "E" }
        internal interface Sets { var Q: Int get() = 0 set(v) { Print("Sets.Q=$v") } }
        public interface Reads { var Q: Int get() = 9 }
        internal interface Both : Reads, Sets { override var Q: Int get() = 1 set(v) { Print("Both.Q=$v") } }
        public open class K : Hidden { func Length() = F().Length }
        public abstract class Abstract : Hidden { func CallOwn() = Own() }
        public struct S(var N: Int) : Hidden { override mutating func Changes() { N += 1 } }
        public open class X : Explicit
        public abstract class AbstractX : Explicit
        internal interface Declares { func G(): String; let N: Int }
        internal interface Gives : Declares { override func Declares.G() = "G"; override var N: Int get() = 1 }
        public abstract class Bodies : Gives { func CallG() = "${(self as Declares).G()} ${(self as Declares).N}" }
        public open class Q : Both
        public open class Stores : Both { override var Q: Int = 2; func Set(value: Int) { (self as Sets).Q = value } }
        public open class Outer {
            protected interface Nested : A { override func F(): String = "N" }
            open class Shown : Nested
        }
        """;

    /// <summary>
    /// A class of the library has an interface that the program cannot use. What this overrides in others runs, and a class of
    /// the program can override it again.
    /// </summary>
    [Fact]
    public async Task HiddenInterface_OverridesMembersOfOthers()
    {
        using var library = new SilkLibrary("Lib", $"{LibraryWithHiddenInterfaces}\nfunc Main() {{ }}");
        await AssertRunsAsync(
            """
            class C : K() { override func F(): String = "four"; override var P: Any get() = "CP" set(v) { Print("C.P=$v") } }
            class D : K(), A
            class E : Abstract(), A { override func A.F(): String = "E" }
            class G : Outer.Shown(), A { override func F(): String = "G" }
            class H : Outer() { class In : Outer.Shown(), A { func Super() = super.F() } }
            open class I : X() { open func F(): Any = "I" }
            class J : X(), A { override func F(): Any = "J" }
            open class M : Bodies() { protected open func G(): String = "M" }
            class L : Stores() { override var Q: Int get() = 3 set(v) { Print("L.Q=$v") } }
            func Show(a: A) { a.P = "x"; Print("${a.F()} ${a.P}") }
            func Main() {
                Show(K()); Show(C()); Show(D()); Show(E()); Show(G()); Show(I()); Show(J())
                Print("${K().F()} ${K().Length()} ${C().Length()} ${H.In().Super()} ${I().F()} ${E().CallOwn()}")
                L().Set(7)
                Print(M().CallG())
            }
            """,
            """
            H.P=x
            H HP
            C.P=x
            four CP
            H.P=x
            H HP
            H.P=x
            E HP
            A.P=x
            G AP
            A.P=x
            E AP
            A.P=x
            J AP
            H 1 4 N I own
            L.Q=7
            G 1

            """,
            library.Options);
    }

    /// <summary>
    /// The members that only such an interface declares are none of the type for the program, and what would need the interface
    /// itself is reported.
    /// </summary>
    [Theory]
    [InlineData("func Use() { K().Own() }", "SILK2065 1:18: The type 'K' has no member named 'Own'")]
    [InlineData("func Use() { S(1).Mine }", "SILK2065 1:19: The type 'S' has no member named 'Mine'")]
    [InlineData("class C : Abstract(), A; func Use() { C().Own() }", "SILK2065 1:43: The type 'C' has no member named 'Own'")]
    [InlineData("class C : K() { func Use() = Own() }", "SILK2002 1:30: The function 'Own' does not exist")]
    [InlineData("class C : K() { override func Own() = \"\" }", "SILK2124 1:31: 'Own' overrides nothing; no base type of 'C' has a member named 'Own'")]
    [InlineData(
        "class C : K() { override func F(): Any = 5 }",
        "SILK2126 1:36: 'F' returns 'Any', but 'Hidden.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData(
        "func Use() { var s = S(1); s.F() }",
        "SILK2285 1:30: Calling the default 'A.F' would change a copy of 'S', because its 'Changes' is 'mutating'; convert it to 'A' first and use that value")]
    [InlineData("func Use() { X().F() }", "SILK2315 1:18: 'Explicit' implements 'A.F' only for 'A'; convert it to 'A' first")]
    [InlineData("class C : X() { override func F() = 1 }", "SILK2319 1:31: 'F' overrides nothing; 'Explicit' implements 'A.F' explicitly")]
    [InlineData("class C : K() { func G() = super.F() }", "SILK2015 1:34: " + OnSuper)]
    [InlineData("class C : K(), A { func G() = super.F() }", "SILK2015 1:37: " + OnSuper)]
    [InlineData("class C : K() { func G() = super<K>.F() }", "SILK2015 1:37: " + OnSuper)]
    [InlineData("class C : Outer.Shown(), A { func G() = super.F() }", "SILK2015 1:47: " + OnSuper)]
    [InlineData("class C : K() { func G() { super.P = super.P } }", "SILK2015 1:34: " + OnSuper, "SILK2015 1:44: " + OnSuper)]
    [InlineData(
        "open class C : Abstract() { open func Own() = 1.ToString() }",
        "SILK2015 1:12: Having 'Own' in 'C' beside the one of an interface that it cannot use is not yet supported by the compiler")]
    [InlineData(
        "open class C : AbstractX() { open func F(): Any = 1 }",
        "SILK2015 1:12: Having 'F' in 'C' beside the one of an interface that it cannot use is not yet supported by the compiler")]
    [InlineData(
        "open class C : Bodies() { open func G(): String = \"C\" }",
        "SILK2015 1:12: Having 'G' in 'C' beside the one of an interface that it cannot use is not yet supported by the compiler")]
    [InlineData(
        "abstract class M : Bodies(); open class C : M() { open let N: Int = 2 }",
        "SILK2015 1:41: Having 'N' in 'C' beside the one of an interface that it cannot use is not yet supported by the compiler")]
    [InlineData("class C : K(), A; func Use() { C().F().Length }", "SILK2065 1:40: The type 'Any' has no member named 'Length'")]
    public void HiddenInterface_CannotBeUsed(string program, params string[] errors)
    {
        using var library = new SilkLibrary("Lib", $"{LibraryWithHiddenInterfaces}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", errors);
    }

    private const string LibraryWithHiddenExplicit = """
        public interface I { func F(): Any; let P: Any }
        public interface K { func F(): String; let P: String }
        internal interface H : I { override func I.F(): String = "H"; override var I.P: String get() = "HP" }
        public abstract class A : H, K { func Show() { Print("${(self as I).F()} ${(self as K).F()} ${(self as I).P} ${(self as K).P}") } }
        public interface Same { func F(): Any }
        public abstract class B : H { override let P: Any = 1; func Show() { Print("${(self as I).F()}") } }
        public abstract class OfSame : B(), Same
        public abstract class Both : H, I, Same { override let P: Any = 1; func Show() { Print((self as I).F()) } }
        public open class Open : H { func Show() { Print("${(self as I).F()}") } }
        public abstract class OfOpen : Open(), Same
        """;

    /// <summary>
    /// An interface that the program cannot use implements a member explicitly. That stays beside a member like it that an abstract
    /// class leaves out and a subclass implements, publicly or explicitly.
    /// </summary>
    [Fact]
    public Task HiddenExplicitImplementation_StaysBesideAMemberThatALibraryLeavesOut() => AssertRunsWithLibraryAsync(
        LibraryWithHiddenExplicit,
        """
        class C : A() { override func F(): String = "C"; override let P: String = "CP" }
        class D : A(), K { override func K.F(): String = "D"; override let K.P: String = "DP" }
        class E : OfOpen() { override func F(): String = "E" }
        func Main() { C().Show(); D().Show(); E().Show(); Print((E() as Same).F()) }
        """,
        "H C HP CP\nH D HP DP\nH\nE\n");

    /// <summary>
    /// The members have the same signature, so .NET would run that of the subclass for both. The library has a bridge to the hidden
    /// body.
    /// </summary>
    [Fact]
    public Task HiddenExplicitImplementation_StaysBesideAMemberWithTheSameSignature() => AssertRunsWithLibraryAsync(
        LibraryWithHiddenExplicit,
        """
        class C : OfSame() { override func F(): String = "C" }
        class D : OfSame(), Same { override func Same.F(): Any = "D" }
        class E : OfSame() { override func F(): Any = "E" }
        class G : Both() { override func F(): Any = "G" }
        func Show(b: B, same: Same) { b.Show(); Print(same.F()) }
        func Main() { Show(C(), C()); Show(D(), D()); Show(E(), E()); G().Show(); Print((G() as Same).F()) }
        """,
        "H\nC\nH\nD\nH\nE\nH\nG\n");

    private const string LibraryWithHiddenSetter = """
        public interface I { let P: Int }
        internal interface H : I { override var P: Int }
        public abstract class A : H { func Set() { (self as H).P = 5; Print((self as I).P) } }
        """;

    /// <summary>
    /// Only an interface that the program cannot use adds the setter of a property. A subclass implements it with the property,
    /// also explicitly and beside one of its own with the same name.
    /// </summary>
    [Fact]
    public Task HiddenSetterThatALibraryLeavesOut_IsImplementedWithTheProperty() => AssertRunsWithLibraryAsync(
        LibraryWithHiddenSetter,
        """
        class C : A(), I { override var I.P: Int = 1 }
        class D : A(), I { override var I.P: Int = 2; var P: String = "own" }
        class E : A() { override var P: Int = 3 }
        func Main() { C().Set(); D().Set(); Print(D().P); E().Set() }
        """,
        "5\n5\nown\n5\n");

    /// <summary>
    /// Only an interface that the program cannot use has the member that an abstract class leaves out. A use on the class means that,
    /// also if a class of a second library adds another interface, whose member the first implements explicitly.
    /// </summary>
    [Fact]
    public async Task HiddenMemberBesideAnExplicitOne_IsUsedOnAClassOfASecondLibrary()
    {
        using var first = new SilkLibrary(
            "First",
            """
            public interface I { let P: Int }
            internal interface N { var P: Int }
            public interface H : I { override var P: Int }
            public abstract class A : H, N { override var H.P: Int get() = 8 set(v) { Print("H $v") }
            }
            func Main() { }
            """);
        using var second = new SilkLibrary(
            "Second",
            """
            public interface J : I { override var P: Int }
            public abstract class M : A(), J
            func Main() { }
            """,
            first.Options);
        await ProgramRunner.AssertRunsAsync(
            """
            class C : M() { override var P: Int get() = 13 set(v) { Print("C $v") }
            }
            func Use(m: M) { m.P = 1; Print(m.P) }
            func Main() { Use(C()); Print((C() as J).P) }
            """,
            "C 1\n13\n8\n",
            second.Options);
    }

    /// <summary>A property that such an interface leaves to subclasses is overridden, also beside a more specific one that a class implements explicitly.</summary>
    [Fact]
    public Task HiddenMemberBesideAMoreSpecificExplicitOne_IsOverridden() => AssertRunsWithLibraryAsync(
        """
        public interface I { let P: Any }
        internal interface N { let P: Any }
        public interface H : I { override let P: String }
        public abstract class A : H, N { override var I.P: String get() = "A" }
        """,
        """
        class C : A() { override let P: Any = "C" }
        func Main() { Print((C() as I).P); Print(C().P) }
        """,
        "A\nC\n");

    /// <summary>
    /// A library class lists an interface again and leaves the member to the explicit implementation that it inherits. A member of a
    /// subclass implements it again only if that subclass lists the interface, too.
    /// </summary>
    [Fact]
    public Task InterfaceListedAgainInTheLibrary_IsImplementedAgainWhereASubclassListsIt() => AssertRunsWithLibraryAsync(
        """
        public interface I { func F(): Any }
        public interface K { func F(): Any }
        public abstract class Explicit : I { override func I.F(): String = "Explicit" }
        public abstract class Again : Explicit(), K, I
        public abstract class Once : Explicit(), K
        """,
        """
        abstract class M : Again(), I
        class C : M() { override func F(): Any = "C" }
        class D : Again() { override func F(): Any = "D" }
        class E : Once() { override func F(): Any = "E" }
        class G : Again(), I { override func F(): Any = "G" }
        func Main() { Print((C() as I).F()); Print((D() as I).F()); Print((E() as I).F()); Print((G() as I).F()) }
        """,
        "Explicit\nExplicit\nExplicit\nG\n");

    /// <summary>
    /// An unrelated member below a library class with an explicit implementation from an interface leaves that as it is. The bridge
    /// that the library has for it does not mean that a class there lists the interface.
    /// </summary>
    [Theory]
    [InlineData("public open class Base : H", "public abstract class Mid : Base() { open func F(): Any = 1 }; public open class A : Mid()")]
    [InlineData("internal interface N : I { override func I.F(): String = \"H\" }; public abstract class Base : N", "public abstract class A : Base() { open func F(): Any = 1 }")]
    public Task ExplicitImplementationThatALibraryBridges_StaysInASubclass(string first, string second) => AssertRunsWithLibraryAsync(
        $$"""
        public interface I { func F(): Any }
        public interface H : I { override func I.F(): String = "H" }
        {{first}}
        {{second}}
        """,
        """
        class C : A() { override func F(): Any = "C" }
        func Main() { Print((C() as I).F()); Print(C().F()) }
        """,
        "H\nC\n");

    private const string LibraryWithHiddenOverrides = """
        public interface I { func F(): Any; let P: Any }
        internal interface H : I { override func F(): String; override let P: String }
        public abstract class A : H { func Lengths() = "${(self as H).F().Length} ${(self as H).P.Length}" }
        """;

    /// <summary>
    /// An abstract class leaves out the override in an interface that the program cannot use. Its subclasses override that, also
    /// below another abstract class that can be extended outside, and a use has the more specific type.
    /// </summary>
    [Fact]
    public Task HiddenOverrideThatALibraryLeavesOut_IsOverriddenAndUsed() => AssertRunsWithLibraryAsync(
        LibraryWithHiddenOverrides,
        """
        public abstract class M : A() { func Own() { Show(F()); Print(self.P.Length) } }
        class C : M() { override func F(): String = "c"; override let P: String = "cp" }
        class D : M(), I { override func F(): String = "ddd"; override let P: String = "dpdp" }
        func Show(x: Any) { Print("Any") }
        func Show(x: String) { Print("String") }
        func Use(a: A) { Print(a.Lengths()); Show(a.F()); Show(a.P) }
        func Main() { Use(C()); Use(D()); C().Own(); Print((D() as I).F()) }
        """,
        "1 2\nString\nString\n3 4\nString\nString\nString\n2\nddd\n");

    /// <summary>
    /// A class of the program can list a <c>protected</c> interface of the library that its subclasses elsewhere cannot use. They
    /// have its members like those of any interface of their base class.
    /// </summary>
    [Fact]
    public Task ProtectedInterfaceOfABaseClassInTheProgram_IsImplementedInASubclass() => AssertRunsWithLibraryAsync(
        "public open class O { protected interface N { func F(): Any } }",
        """
        class X : O() {
            internal abstract class P : O.N { override func F(): Any = 1 }
            internal abstract class Q : O.N { func G() = (self as O.N).F() }
        }
        class Y : X.P()
        class Z : X.Q() { override func F(): Any = 2 }
        func Main() { Print(Y().F()); Print(Z().G()) }
        """,
        "1\n2\n");

    /// <summary>A subclass that leaves out such a member is reported. .NET could not load it.</summary>
    [Theory]
    [InlineData(LibraryWithHiddenOverrides, "class C : A()", "SILK2198 1:7: 'C' does not implement 'H.F(): String' and 'H.P: String'")]
    [InlineData(LibraryWithHiddenOverrides, "abstract class B : A(), I; class C : B()", "SILK2198 1:34: 'C' does not implement 'H.F(): String' and 'H.P: String'")]
    [InlineData(
        "public interface I { func F() = 1 }; internal interface H : I { override func F(): Int }; public abstract class A : H, I",
        "class C : A()",
        "SILK2198 1:7: 'C' does not implement 'H.F(): Int'")]
    [InlineData(
        "public open class O { protected interface N { func F(): Int } }",
        "class X : O() { internal abstract class P : O.N }; class Y : X.P()",
        "SILK2198 1:58: 'Y' does not implement 'N.F(): Int'")]
    [InlineData(LibraryWithHiddenSetter, "class C : A()", "SILK2198 1:7: 'C' does not implement 'H.P: Int'")]
    [InlineData(
        LibraryWithHiddenSetter,
        "interface J : I { override var P: Int get() = 3 set(v) { } }; class C : A(), J",
        "SILK2267 1:78: 'C' inherits 'P' from both 'H' and 'J'; override it to choose one")]
    public void HiddenMemberThatASubclassLeavesOut_IsReported(string library, string program, string expected)
        => AssertDiagnosticsAsInOneProgram(library, program, expected);

    /// <summary>
    /// An interface of C# takes the body away from a member that a class of the library has only as a default.
    /// </summary>
    [Theory]
    [InlineData("public open class A : System.IGreeter { override let Target: String = \"a\" }", "class C : A(), System.ISilentGreeter")]
    [InlineData(
        "public open class Z : System.IGreeter { override let Target: String = \"z\" }; public abstract class A : Z(), System.ISilentGreeter",
        "class C : A()")]
    public void DefaultOfTheLibraryThatADotNetInterfaceTakesAway_IsLeftOut(string library, string program)
        => AssertDiagnosticsAsInOneProgram(TestReferences.WithLibrary, library, program, "SILK2198 1:7: 'C' does not implement 'IGreeter.Greeting: String'");

    /// <summary>
    /// Asserts that <paramref name="program"/> has exactly <paramref name="errors"/>, whether <paramref name="library"/> is
    /// part of it or a library that it uses.
    /// </summary>
    internal static void AssertDiagnosticsAsInOneProgram(string library, string program, params string[] errors)
        => AssertDiagnosticsAsInOneProgram(CompilationOptions.Default, library, program, errors);

    /// <summary>
    /// Does what the other overload does with <paramref name="options"/> for the library and the program.
    /// </summary>
    internal static void AssertDiagnosticsAsInOneProgram(CompilationOptions options, string library, string program, params string[] errors)
    {
        AssertDiagnostics(options, $"{program}; func Main() {{ }}\n{library}", errors);
        using var compiled = new SilkLibrary("Lib", $"{library}\nfunc Main() {{ }}", options);
        AssertDiagnostics(compiled.Options, $"{program}; func Main() {{ }}", errors);
    }

    private const string OnSuper = "Using a member on 'super' that an interface which the program cannot use overrides is not yet supported by the compiler";

    /// <summary>
    /// A call can leave out what has <c>null</c>, or a literal for a nullable primitive type, as its default value, of functions of
    /// every kind, and an override in the program has the default values of the library.
    /// </summary>
    [Fact]
    public Task DefaultValueThatIsNull_CanBeLeftOut() => AssertRunsWithLibraryAsync(
        """
        public struct Place(let X: Int? = null, let Y: Int? = 2)
        public open class Base(let Name: String? = null, let Size: Long? = 7) {
            init(n: Int, text: String? = null) : self(text, n) { }
            func Call(a: String? = null, at: Place? = null, day: DayOfWeek? = null, any: Any? = null) = "$a $at $day $any"
            open func Open(a: Int? = null, b: Bool? = true) = "$a $b"
        }
        public interface Shows { func Show(a: Int? = null, at: Place? = null): String; func Twice(at: Place? = null) = "$at" }
        public struct Card(let N: Int) : Shows { override func Show(a: Int?, at: Place?) = "$N $a $at" }
        """,
        """
        class Derived(n: Int? = null, let Next: Int = n ?? 6) : Base(Size: n), Shows {
            override func Open(a: Int?, b: Bool?) = "[${super.Open()} ${super.Open(a, b)}]"
            override func Show(a: Int?, at: Place?) = "derived $a $at"
            func Own() = Call(at: Place(3))
        }
        func Main() {
            Print("${Place()} ${Place(Y: null)} ${Place(1)}")
            Print("${Base().Name} ${Base().Size} ${Base("n").Size} ${Base(n: 3).Name} ${Base(n: 3).Size}")
            Print("${Base().Call()}, ${Base().Call("a", day: .Friday)}, ${Derived().Own()}")
            Print("${Base().Open()}, ${Derived().Open()}, ${(Derived() as Base).Open(b: false)}, ${Derived(4).Size} ${Derived().Next}")
            let shows: Shows? = Derived()
            Print("${shows?.Show()}, ${shows?.Twice()}, ${Card(1).Show(at: Place())}, ${Card(1).Twice()}, ${Derived().Show(5)}")
        }
        """,
        """
        Place(X=null, Y=2) Place(X=null, Y=null) Place(X=1, Y=2)
        null 7 7 null 3
        null null null null, a null Friday null, null Place(X=3, Y=2) null null
        null true, [null true null true], [null true null false], 4 6
        derived null null, null, 1 null Place(X=null, Y=2), null, derived 5 null

        """);
}
