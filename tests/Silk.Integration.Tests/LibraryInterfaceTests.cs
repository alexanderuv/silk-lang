using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Interfaces of another Silk assembly that override members of the interfaces they extend, or implement them explicitly. A
/// program that uses them does the same as one that declares them itself.
/// </summary>
public sealed class LibraryInterfaceTests
{
    /// <summary>
    /// The compiler's own methods for the bodies of the overrides are no members that a type has to implement.
    /// </summary>
    [Fact]
    public Task DefaultsOfTwoInterfaces_AreOverriddenByOneMember() => AssertRunsWithLibraryAsync(
        """
        public interface T { func F() = "T"; var P: String get() = "t" }
        public interface L : T { override func F() = "L"; override var P: String get() = "l" }
        public interface R : T { override func F() = "R"; override var P: String get() = "r" }
        """,
        """
        class D : L, R { override func F() = "D"; override let P: String = "d" }
        struct S : L, R { override func F() = "S"; override let P: String = "s" }
        func Main() {
            Print("${D().F()} ${D().P} ${S().F()} ${S().P}")
            let t: T = S()
            Print("${t.F()} ${t.P} ${(D() as R).F()} ${(D() as L).P}")
        }
        """,
        """
        D d S s
        S s D d

        """);

    /// <summary>
    /// A member has the more specific type of an override, with or without a body, and the setter that an override adds.
    /// </summary>
    [Fact]
    public Task Override_GivesTheMemberItsTypeAndItsSetter() => AssertRunsWithLibraryAsync(
        """
        public interface T { let P: Any; func F(): Any; var Q: Any get() = 0; let N: Int }
        public interface M : T { override let P: String; override func F(): String; override var Q: String get() = "quiet"; override var N: Int }
        """,
        """
        class C : M {
            override let P: String = "text"
            override func F() = "four"
            override var N: Int = 1
        }
        class Default : M { override let P = "x"; override func F() = super.Q + "!"; override var N: Int get() = 5 set(v) { Print("set $v") } }
        func Read(m: M) = m.P.Length + m.F().Length + m.Q.Length
        func Put(m: M) { m.N = 7; m.N += 2 }
        func Main() {
            let c = C()
            Put(c)
            Put(Default())
            Print("${Read(c)} ${c.N} ${c.Q.Length} ${Default().F()} ${(c as T).N} ${(c as T).Q}")
        }
        """,
        """
        set 7
        set 7
        13 9 5 quiet! 9 quiet

        """);

    /// <summary>
    /// An interface that extends two with the same default decides which one runs, on <c>super</c> too.
    /// </summary>
    [Fact]
    public Task Override_DecidesBetweenTheDefaultsOfTwoInterfaces() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F() = "A"; var P: Int get() = 1 }
        public interface B { func F() = "B"; var P: Int get() = 2 }
        public interface J : A, B { override func F() = "J"; override var P: Int get() = 3 }
        public interface K : J { override func F() = "K" + super.F() }
        """,
        """
        class C : J
        struct S : K
        interface Own : K { override func F() = "own " + super.F() }
        class D : Own { override var P: Int get() = super.P + 10 }
        func Main() {
            let k: K = D()
            Print("${C().F()} ${C().P} ${S().F()} ${S().P} ${D().F()} ${D().P}")
            Print("${k.F()} ${k.P} ${(k as A).F()} ${(k as B).P} ${(C() as B).F()}")
        }
        """,
        """
        J 3 KJ 3 own KJ 13
        own KJ 13 own KJ 13 J

        """);

    /// <summary>
    /// An interface of the library implements a member explicitly: only a call through the interface of that one runs it, and
    /// the member of the same name in another interface stays one of the type.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_RunsOnlyThroughItsInterface() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F() = "A"; let P: Any; let Q: Any; func Twice() = F() + F() }
        public interface B { func F() = "B"; let P: Any }
        public interface J : A, B { override func A.F() = "J"; override var A.Q: String get() = "q" }
        public interface K : J { override func A.F() = "K" }
        """,
        """
        class C : J { override let P: Any = 1 }
        struct S(override let P: Any) : K
        class Again : J, A { override func F() = "again"; override let P: Any = 2 }
        func Both(j: J) = "${j.F()} ${j.P}"
        func Main() {
            let c = C()
            Print("${c.F()} ${(c as A).F()} ${(c as B).F()} ${c.P} ${(c as A).Q} ${(c as B).P} ${c.Twice()}")
            let s = S(3)
            Print("${s.F()} ${(s as A).F()} ${(s as A).Q} ${s.P} ${Both(s)} ${Both(c)}")
            let again = Again()
            Print("${again.F()} ${(again as A).F()} ${(again as B).F()} ${(again as A).P}")
        }
        """,
        """
        B J B 1 q 1 JJ
        B K q 3 B 3 B 1
        again again again 2

        """);

    /// <summary>
    /// .NET would take a public method of a class for the interface member below an abstract class. The method that runs the
    /// explicit implementation instead can be called in another assembly.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_KeepsRunningBesideAMethodOfTheClass() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): String; var P: Int }
        public interface J : A { override func A.F() = "J"; override var A.P: Int get() = 1 set(v) { Print("set $v") } }
        """,
        """
        abstract class Base : J
        open class C : Base() { open func F(): String = "C"; open var P: Int = 5 }
        func Main() {
            let a: A = C()
            a.P = 4
            Print("${C().F()} ${a.F()} ${C().P} ${a.P}")
        }
        """,
        """
        set 4
        C J 5 1

        """);

    /// <summary>
    /// An override has the default values of what it overrides, and its own parameter names. An overload of the overridden
    /// method is as close as the override is.
    /// </summary>
    [Fact]
    public Task Override_HasTheDefaultValuesAndTheLevelOfWhatItOverrides() => AssertRunsWithLibraryAsync(
        """
        public interface T { func F(n: Int = 3, m: Int = 4): Any = n + m; func G(x: Any) = "any"; func G(x: String) = "string" }
        public interface M : T { override func F(first: Int, second: Int): String = "$first,$second"; override func G(x: Any) = "M" }
        public interface Both : T, M
        """,
        """
        class C : M
        class D : Both { override func F(a: Int, b: Int) = super.F(b, a) + "!" }
        func Lengths(m: M, both: Both) = "${m.F().Length} ${m.F(second: 1).Length} ${both.F(10).Length} ${both.G("x")} ${m.G(1)}"
        func Main() {
            Print("${C().F()} ${C().F(1)} ${C().F(second: 5)} ${D().F(1)} ${C().G("x")} ${C().G(2)}")
            Print(Lengths(C(), D()))
        }
        """,
        """
        3,4 1,4 3,5 4,1! string M
        3 3 5 string M

        """);

    /// <summary>
    /// Code of the program that runs an override of the library on <c>super</c>, and an override of the library that does.
    /// </summary>
    [Fact]
    public Task Override_RunsOnSuper() => AssertRunsWithLibraryAsync(
        """
        public interface T {
            func F(n: Int): Any = "T$n"
            func F(s: String): String = "T$s"
            var P: Any
                get() = "tp"
                set(v) { Print("T set $v") }
        }
        public interface M : T {
            override func F(n: Int): String = "M" + super.F(n)
            override var P: Any
                get() = "mp"
                set(v) { Print("M set $v") }
        }
        public interface N : M { override func F(s: String): String = "N" + super.F(s) }
        """,
        """
        class C : N {
            override func F(n: Int): String = super.F(n).ToUpper() + super<N>.F(n)
            override func F(s: String) = super<N>.F(s)
            override var P: Any
                get() = super.P
                set(v) { super<N>.P = v }
        }
        struct S(var N: Int) : N { mutating func Set() { P = N; self.P = 2; N = 3 } }
        interface I : N {
            override var P: Any
                get() = super.P
                set(v) { super.P = v }
        }
        class Use : I
        func Main() {
            let c = C()
            c.P = 5
            Print("${c.F(1)} ${c.F("x")} ${c.P}")
            var s = S(1)
            s.Set()
            Print("$s ${s.F(3)} ${s.F("q")}")
            (Use() as T).P = 9
        }
        """,
        """
        M set 5
        MT1MT1 NTx mp
        M set 1
        M set 2
        S(N=3) MT3 NTq
        M set 9

        """);

    /// <summary>
    /// The setter of an override in a Silk interface changes no struct, also when it overrides the default one of a C#
    /// interface, which can (rule 4.4). So it can be used on any struct, and no copy of the struct is stored back.
    /// </summary>
    [Fact]
    public Task SetterThatOverridesOneOfACSharpInterface_CanBeUsedOnAnyStruct() => AssertRunsWithLibraryAsync(
        """
        public interface J : IMixer {
            override var Gain: Int
                get() = 7
                set(v) { Print("J $v") }
        }
        """,
        """
        struct M(var Z: Int) : J { func Use() { Gain = 1; self.Gain += 1 } }
        class Box {
            var It: M = M(1)
                set(value) { Print("It"); field = value }
        }
        func Main() {
            let m = M(1)
            m.Gain = 5
            m.Use()
            M(2).Gain = 6
            Box().It.Gain = 3
            let mixer: IMixer = m
            mixer.Gain = 4
            Print("${m.Gain} ${mixer.Gain}")
        }
        """,
        """
        J 5
        J 1
        J 8
        J 6
        J 3
        J 4
        7 7

        """,
        TestReferences.WithLibrary);

    /// <summary>
    /// The override that runs, and that names the parameters and has the type, is the most derived one, whatever the order of
    /// the interfaces in metadata is. That follows the order of the declarations, and differs again between libraries.
    /// </summary>
    [Theory]
    [InlineData(new[] { 0, 1, 2, 3 })]
    [InlineData(new[] { 3, 2, 1, 0 })]
    [InlineData(new[] { 0, 1 }, new[] { 2, 3 })]
    [InlineData(new[] { 0, 1 }, new[] { 3, 2 })]
    [InlineData(new[] { 0 }, new[] { 1 }, new[] { 2 }, new[] { 3 })]
    public Task MostDerivedOverride_IsUsedWhateverTheOrderIs(params int[][] libraries)
    {
        string[] interfaces =
        [
            "public interface T { func F(): Any = \"T\"; func Sub(p: Int, q: Int): Int; let P: Any }",
            "public interface M : T { override func F(): Any = \"M\"; override func Sub(a: Int, b: Int) = a - b; override let P: Any }",
            "public interface X : M { override func F(): String = \"X\"; override func Sub(b: Int, a: Int) = b - a; override var P: String get() = \"XP\" }",
            "public interface Y : X",
        ];
        return AssertRunsWithLibrariesAsync(
            [.. libraries.Select(library => string.Join('\n', library.Select(i => interfaces[i])))],
            """
            class C : Y
            class D : Y { override func F() = super<Y>.F() + super.F() }
            func Show(value: Any) = "any $value"
            func Show(value: String) = "string $value"
            func Main() {
                let y: Y = C()
                Print("${y.Sub(a: 1, b: 10)} ${Show(y.F())} ${y.P.Length} ${D().F()}")
            }
            """,
            """
            9 string X 2 XX

            """);
    }

    /// <summary>
    /// Of two overrides that do not override each other, a use names the one that says the most (rule 4.9.1).
    /// </summary>
    [Theory]
    [InlineData("M, N")]
    [InlineData("N, M")]
    public Task OverridesOfTheSameMember_AreUsedAsTheOneThatSaysTheMost(string extended) => AssertRunsWithLibraryAsync(
        $$"""
        public interface T { func F(): Any; let P: Any; let Q: Int }
        public interface M : T { override func F(): String; override let P: String; override var Q: Int }
        public interface N : T { override func F(): Any; override let P: Any; override let Q: Int }
        public interface K : {{extended}}
        """,
        """
        class C : K { override func F() = "text"; override let P = "p"; override var Q: Int = 1 }
        func Use(k: K) { k.Q = 5; Print("${k.F().Length} ${k.P.Length} ${k.Q}") }
        func Main() { Use(C()) }
        """,
        """
        4 1 5

        """);

    /// <summary>
    /// A class that lists an interface of its library base class again also has the overrides of that in other interfaces of
    /// the base class, because .NET has one implementation for all of them.
    /// </summary>
    [Fact]
    public Task InterfaceListedAgain_KeepsTheOverridesThatTheBaseClassHas() => AssertRunsWithLibraryAsync(
        """
        public interface T { func F(): Any = "T"; let P: Int }
        public interface M : T { override func F(): String = "M"; override var P: Int }
        public open class B : M { override var P: Int = 1 }
        public class Reader { public func Read(m: M) = m.F().Length }
        """,
        """
        class Same : B(), T
        class Own : B(), T { override func F() = "own"; override var P: Int = 3 }
        class Explicit : B(), T { override func T.F(): String = "explicit"; override var T.P: Int = 4 }
        func Set(m: M) { m.P = 9; let t: T = m; Print("${m.F()} ${Reader().Read(m)} ${m.P} ${t.P}") }
        func Main() {
            Set(Same())
            Set(Own())
            let own = Own()
            own.P = 6
            Print((own as M).P)
            Set(Explicit())
        }
        """,
        """
        M 1 9 9
        own 3 9 9
        6
        explicit 8 9 9

        """);

    /// <summary>
    /// An explicit implementation in an interface that only the library base class lists keeps running, also where a method of
    /// a class in between has the name (rules 4.10.3 and 4.10.6). No type here lists that interface.
    /// </summary>
    [Fact]
    public Task ExplicitImplementationThatABaseClassHas_KeepsRunningWhereTheInterfaceIsListedAgain() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any; func G(): Any = "A"; var P: Int get() = 1 }
        public interface J : A { override func A.F() = "J"; override func A.G() = "JG"; override var A.P: Int get() = 2 }
        public open class B : J
        public abstract class AB : J
        """,
        """
        class Again : B(), A
        class Own : B(), A { override func F(): Any = "own" }
        open class Between : AB() { open func F(): Any = "between"; open func G(): Any = "between"; open let P: Int = 3 }
        class Below : Between(), A
        class BelowOwn : Between(), A { override func G() = "own" }
        func Show(a: A) { Print("${a.F()} ${a.G()} ${a.P}") }
        func Main() {
            Show(Again())
            Show(Own())
            Show(Between())
            Show(Below())
            Show(BelowOwn())
            Print("${Below().F()} ${Below().P}")
        }
        """,
        """
        J JG 2
        own JG 2
        J JG 2
        J JG 2
        J own 2
        between 3

        """);

    /// <summary>
    /// A class of the program implements the members of an interface that only its abstract library base class has, as in one
    /// program (rule 4.10.3). A method that is unrelated to an explicit implementation does not replace it, although .NET
    /// would take it there.
    /// </summary>
    [Fact]
    public Task MethodBelowAnAbstractClassOfALibrary_ImplementsTheMembersOfItsInterfaces() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): String = "A"; func G(): String = "G"; var P: Int get() = 1 }
        public interface J : A { override func A.F() = "J"; override var P: Int get() = 2 }
        public abstract class B : J
        public abstract class Plain : A
        """,
        """
        open class C : B() { open func F(): String = "C"; override func G(): String = "CG"; override let P: Int = 3 }
        abstract class Between : B() { open func F(): String = "Between" }
        class Below : Between()
        class Late : Between() { override func G(): String = "Late"; override func F() = "LateF" }
        open class D : Plain() { override func F(): String = "D" }
        class Again : B(), A { override func F() = "Again" }
        func Show(a: A) { Print("${a.F()} ${a.G()} ${a.P}") }
        func Main() {
            Show(C())
            Show(Below())
            Show(Late())
            Show(D())
            Show(Again())
            Print("${C().F()} ${C().G()} ${C().P} ${Late().F()}")
        }
        """,
        """
        J CG 3
        J G 2
        J Late 2
        D G 1
        Again G 2
        C CG 3 LateF

        """);

    /// <summary>
    /// The same holds for an abstract class of C#: the default of the interface keeps running.
    /// </summary>
    [Fact]
    public Task MethodBelowAnAbstractClassOfCSharp_ReplacesNoDefaultOfItsInterfaces() => AssertRunsAsync(
        """
        import System
        open class Own : UnmixedBase() { open var Gain: Int = 5 }
        class Listed : UnmixedBase(), IMixer { override var Gain: Int = 6 }
        func Show(mixer: IMixer) { mixer.Gain = 3; Print(mixer.Gain) }
        func Main() { let own = Own(); Show(own); Print(own.Gain); Show(Listed()) }
        """,
        """
        gain 3
        1
        5
        3

        """,
        TestReferences.WithLibrary);

    /// <summary>
    /// The type of a default is inferred from the member of a library class that a class below it has instead, whichever of the
    /// two is bound first.
    /// </summary>
    [Fact]
    public Task DefaultInferredFromAClassBelowALibraryClass_HasTheTypeOfItsMember() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): String; func G(x: Int = 1): String; let P: String; func H(): Any }
        public open class C : B {
            override func F() = "C"
            override func G(x: Int) = "C$x"
            override let P: String = "CP"
            override func H(): Any = "CH"
        }
        public open class K : C() {
            override func F() = "K"
            override func G(x: Int) = "K$x"
            override let P: String = "KP"
            override func H(): String = "KHH"
        }
        public open class Echoes { public open func Echo(v: Int): String = "E$v" }
        public open class L : Echoes() { override func Echo(v: Int): String = "L$v" }
        """,
        """
        func First() = D().F()
        class Holder { let Q = D().G() }
        interface J : B {
            override func F() = First()
            override func G(x: Int) = Holder().Q
            override var P: String get() = D().P
            override func H() = D().H()
        }
        interface OfProperty : B { override func F() = E().P }
        interface Defaults { func Echo(v: Int = 4) = Below().Echo(2) }
        class D : K(), J
        class E : K(), OfProperty
        class Below : L(), Defaults
        func Main() {
            Print("${D().F()} ${D().G()} ${D().P} ${D().H().Length} ${(D() as J).F()} ${(D() as B).G(2)} ${E().F()} ${Below().Echo()}")
        }
        """,
        """
        K K1 KP 3 K K2 K L4

        """);

    /// <summary>
    /// The same holds for a member that an abstract class of a library leaves to its subclasses, also one of an interface that
    /// the program cannot use.
    /// </summary>
    [Fact]
    public Task DefaultInferredFromAClassBelowAnAbstractLibraryClass_HasTheTypeOfItsMember() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): String; let P: String }
        public abstract class K : B
        interface Hidden { func G(): String }
        public abstract class L : Hidden
        """,
        """
        interface J : B { override func F() = D().F() }
        interface OfProperty : B { override func F() = E().P }
        interface Own { func G() = Last().G() }
        class D : K(), J { override func F() = "D"; override let P = "DP" }
        class E : K(), OfProperty { override let P = D().F() + "E" }
        class Last : L(), Own { override func G() = "G" }
        func Main() { Print("${D().F()} ${E().F()} ${Last().G()} ${(Last() as Own).G()}") }
        """,
        """
        D DE G G

        """);

    /// <summary>
    /// On <c>super</c>, a default that says more is used instead of the member that the library's class leaves out, also where
    /// a class of the program is between the two.
    /// </summary>
    [Fact]
    public Task DefaultThatSaysMoreThanAMemberLeftOut_RunsOnSuper() => AssertRunsWithLibraryAsync(
        """
        public interface B { let P: Any; func G(): Any }
        public abstract class L : B
        """,
        """
        interface Own : B { override var P: String get() = "own"; override func G() = Name() }
        func Name() = "name"
        abstract class Mid : L(), Own
        class Last : Mid() { override var P: String get() = "last " + super.P; override func G() = "last " + super.G() }
        func Main() { Print("${Last().P} ${Last().G()}") }
        """,
        """
        last own last name

        """);

    /// <summary>
    /// A static method has nothing to do with the default, although the library's class leaves out a member of its name.
    /// </summary>
    [Fact]
    public async Task DefaultInferredFromAStaticMethodOfALibraryClass_HasItsType()
    {
        using var library = new SilkLibrary("Lib", """
            interface Hidden { func Play(x: Int): String; func G(): String }
            public abstract class L : System.SharedTape(), Hidden
            func Main() { }
            """, TestReferences.WithLibrary);
        await AssertRunsAsync(
            """
            interface Own { func Play(x: Int) = Mid.Play() }
            abstract class Mid : L(), Own
            class Last : Mid() { override func Play(x: Int) = "last"; override func G() = "G" }
            func Main() { Print("${Last().Play(1)} ${Mid.Play()}") }
            """,
            "last SharedTape.Play\n",
            library.Options);
        AssertDiagnostics(
            library.Options,
            "interface Own { func G() = Mid.G(); func Play(x: Int) = Mid.G }; abstract class Mid : L(), Own; func Main() { }",
            "SILK2067 1:32: 'Mid.G' is not static; use it through a value of type 'Mid'",
            "SILK2067 1:61: 'Mid.G' is not static; use it through a value of type 'Mid'");
        AssertDiagnostics(
            library.Options,
            "interface Own { func G() = Mid.G }; abstract class Mid : L(), Own; func Main() { }",
            "SILK2067 1:32: 'Mid.G' is not static; use it through a value of type 'Mid'");
    }

    /// <summary>
    /// The type of the default decides whether it says more than the member that the library's class leaves out for an interface
    /// which the program cannot use. A use that needs to know that cannot give the type.
    /// </summary>
    [Fact]
    public void DefaultInferredFromAMemberThatALibraryClassLeavesOut_NeedsAType()
    {
        using var library = new SilkLibrary("Lib", """
            interface Hidden { func G(): String }
            public abstract class L : Hidden
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            """
            interface Own { func G() = Pick().G() }
            abstract class Mid : L(), Own
            class Last : Mid() { override func G() = "G" }
            func Pick(): Mid = Last()
            func Main() { }
            """,
            "SILK2028 1:22: The return type of 'Own.G' cannot be inferred because its body depends on it; add a return type annotation");
    }

    /// <summary>
    /// Members whose types do depend on each other are still reported.
    /// </summary>
    [Theory]
    [InlineData("interface J : B { override func F() = (D() as J).F() }",
        "SILK2028 1:33: The return type of 'J.F' cannot be inferred because its body depends on it; add a return type annotation")]
    [InlineData("interface J : B { override func F() = D().F(); func X() = Y(); func Y() = X() }",
        "SILK2028 1:53: The return type of 'J.X' cannot be inferred because its body depends on it; add a return type annotation",
        "SILK2028 1:69: The return type of 'J.Y' cannot be inferred because its body depends on it; add a return type annotation")]
    [InlineData("class H { let Q = (D() as J).X() }; interface J : B { override func F() = D().F(); func X() = H().Q + D().F() }",
        "SILK2131 1:15: The type of 'Q' cannot be inferred because its initializer depends on it; add a type annotation",
        "SILK2028 1:89: The return type of 'J.X' cannot be inferred because its body depends on it; add a return type annotation")]
    public void DefaultsThatDependOnEachOtherBelowALibraryClass_NeedAType(string program, params string[] expected)
    {
        const string Library = """
            public interface B { func F(): String }
            public open class C : B { override func F() = "C" }
            public open class K : C() { override func F() = "K" }
            """;
        program += "; class D : K(), J; func Main() { }";
        AssertDiagnostics($"{program}\n{Library}", expected);
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, program, expected);
    }

    /// <summary>
    /// The overrides of a .NET member in a library, those that a library class has already, and a further library in between.
    /// </summary>
    [Fact]
    public async Task Override_IsFoundThroughClassesAndOtherLibraries()
    {
        using var first = new SilkLibrary("First", """
            import System
            public interface T { func F(): Any; let P: Any }
            public interface M : T, ICloneable { override func F(): String; override var P: String get() = "M"; override func Clone(): Any = "clone" }
            public open class Page : M { override func F() = "page" }
            func Main() { }
            """);
        using var second = new SilkLibrary("Second", """
            public interface N : M { override func F(): String = "N" }
            func Main() { }
            """, first.Options);
        await AssertRunsAsync("""
            import System
            class C : N
            class Own : Page(), M
            class Other : Page(), N { override func F() = "other" }
            func Main() {
                Print("${C().F().Length} ${C().P.Length} ${C().Clone()} ${(C() as ICloneable).Clone()} ${(C() as T).F()}")
                Print("${Own().F()} ${(Own() as M).F().Length} ${(Own() as T).P} ${Other().F()} ${(Other() as T).F()}")
            }
            """, """
            1 1 clone clone N
            page 4 M other other

            """, second.Options);
    }

    [Theory]
    // Overrides that do not fit the more specific type or the setter of the library's override.
    [InlineData("class C : M { override let P: Any = 5; override let N: Int = 1 }",
        "SILK2126 1:31: 'P' returns 'Any', but 'M.P' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
        "SILK2211 1:53: Property 'N' must have a setter because 'M.N' has one")]
    [InlineData("class C : M { }", "SILK2198 1:7: 'C' does not implement 'M.P: String' and 'M.N: Int'")]
    // The explicit implementation is no member.
    [InlineData("class C : E; func G(e: E, c: C) { e.F(); c.F() }",
        "SILK2315 1:37: 'E' implements 'D.F' only for 'D'; use it on '(... as D)'",
        "SILK2315 1:44: 'E' implements 'D.F' only for 'D'; use it on '(... as D)'")]
    // Neither default comes before the other.
    [InlineData("class C : L, R",
        "SILK2267 1:14: 'C' inherits 'F' from both 'L' and 'R'; override it to choose one")]
    // The override that the base class has.
    [InlineData("class C : B(), T { override let P: Any = 5; override var N: Int = 1 }",
        "SILK2126 1:36: 'P' returns 'Any', but 'M.P' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("class C : B(), T { override let T.P: Any = 5; override let T.N: Int = 1 }",
        "SILK2126 1:38: 'P' returns 'Any', but 'M.P' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
        "SILK2211 1:62: Property 'N' must have a setter because 'M.N' has one")]
    // A member that only the interface of the base class implements explicitly.
    [InlineData("class C : Bound(), D; func G(c: C) { c.F() }",
        "SILK2315 1:40: 'E' implements 'D.F' only for 'D'; use it on '(... as D)'")]
    [InlineData("func G(w: Word) { w.`class`() }",
        "SILK2315 1:21: 'Word' implements 'in.class' only for 'in'; use it on '(... as `in`)'")]
    [InlineData("func G(n: Box.Nested) { n.F() }",
        "SILK2315 1:27: 'Nested' implements 'I.F' only for 'I'; use it on '(... as Box.I)'")]
    // Of a method and a property, the message names the kind that is used. The type itself has neither.
    [InlineData("func G(k: Kinds) { k.F; k.F() }; func H() { Kinds.F }",
        "SILK2315 1:22: 'Kinds' implements 'Named.F' only for 'Named'; use it on '(... as Named)'",
        "SILK2315 1:27: 'Kinds' implements 'D.F' only for 'D'; use it on '(... as D)'",
        "SILK2065 1:51: The type 'Kinds' has no member named 'F'")]
    // One error for both of the methods that an interface overrides together (rule 4.10.7).
    [InlineData("class C : Gets { let X: Int = 1 }",
        "SILK2330 1:22: The getter of 'C.X' cannot implement the method 'Get1.get_X'; implement it explicitly, as 'override func Get1.get_X'")]
    // No property or method fits the others (rule 4.9.1).
    [InlineData("func G(v: Vs, w: Ws) { v.V.Length; v.V = 1; w.V; w.F() }",
        "SILK2227 1:26: 'V' is ambiguous between 'V2.V' and 'V1.V'; convert the value to one of these interfaces first",
        "SILK2227 1:38: 'V' is ambiguous between 'V2.V' and 'V1.V'; convert the value to one of these interfaces first",
        "SILK2227 1:47: 'V' is ambiguous between 'W1.V' and 'W2.V'; convert the value to one of these interfaces first",
        "SILK2227 1:52: 'F' is ambiguous between 'W1.F' and 'W2.F'; convert the value to one of these interfaces first")]
    // The .NET base class implements 'ICloneable.Clone', so the default of the library would not run, and an 'Any' fits no 'String'.
    [InlineData("class C : System.Net.Http.Headers.MediaTypeHeaderValue(\"a/b\"), Copied",
        "SILK2198 1:7: 'C' does not implement 'Copied.Clone(): String'")]
    [InlineData("class C : L, E",
        "SILK2267 1:14: 'C' inherits 'F' from both 'L' and 'E'; override it to choose one")]
    public void WhatTheOverridesOfTheLibraryDoNotAllow_IsAnError(string program, params string[] expected)
    {
        const string Library = """
            public interface T { let P: Any; let N: Int }
            public interface M : T { override let P: String; override var N: Int }
            public interface D { func F() = "D" }
            public interface L : D { override func F() = "L" }
            public interface R : D { override func F() = "R" }
            public interface E : D { override func D.F() = "E" }
            public interface Named { let F: String }
            public interface Kinds : D, Named { override func D.F() = "D"; override var Named.F: String get() = "Named" }
            public interface `in` { func `class`() = "in" }
            public interface Word : `in` { override func `in`.`class`() = "Word" }
            public class Box { public interface I { func F() = "I" }; public interface Nested : I { override func I.F() = "N" } }
            public abstract class B : M
            public open class Bound : E
            public interface Get1 { func get_X(): Int }
            public interface Get2 { func get_X(): Int }
            public interface Gets : Get1, Get2 { override func get_X(): Int }
            public interface V1 { let V: String }
            public interface V2 { var V: Any }
            public interface Vs : V1, V2
            public interface W { let V: Any; func F(): Any }
            public interface W1 : W { override let V: String; override func F(): String }
            public interface W2 : W { override let V: System.Version; override func F(): System.Version }
            public interface Ws : W1, W2
            public interface Copied : System.ICloneable { override func Clone(): String = "copy" }
            """;
        AssertDiagnostics($"{program}; func Main() {{ }}\n{Library}", expected);
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// A member that an abstract class of a library leaves out, and that another interface of the library overrides, is
    /// reported once, as the override. The first override has no default to override, and the second takes one away.
    /// </summary>
    [Theory]
    [InlineData("class C : Leaves()", "SILK2198 1:7: 'C' does not implement 'M.F(): String' and 'M.G(): String'")]
    [InlineData("class C : Leaves(), T", "SILK2198 1:7: 'C' does not implement 'M.F(): String' and 'M.G(): String'")]
    [InlineData("class C : Leaves(), M", "SILK2198 1:7: 'C' does not implement 'M.F(): String' and 'M.G(): String'")]
    [InlineData("abstract class B : Leaves(); class C : B()", "SILK2198 1:36: 'C' does not implement 'M.F(): String' and 'M.G(): String'")]
    [InlineData("class C : Leaves(), T { override func F() = \"f\" }", "SILK2198 1:7: 'C' does not implement 'M.G(): String'")]
    public void OverrideThatAnAbstractClassOfTheLibraryLeavesOut_IsReportedOnce(string program, string expected)
    {
        AssertDiagnostics($"{program}; func Main() {{ }}\n{LibraryThatLeavesOut}", expected);
        using var library = new SilkLibrary("Lib", $"{LibraryThatLeavesOut}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// A class whose base classes implement members apart must implement them again if it lists an interface of the library
    /// that joins them (rule 4.10.6).
    /// </summary>
    [Theory]
    [InlineData("override func F() = \"C2\"; override let P = 2", "J")]
    [InlineData("override func F() = \"C2\"; override let P = 2", "Default")]
    [InlineData("override func B.F() = \"C2\"; override let B.P = 2", "J")]
    [InlineData("override func B.F() = \"C2\"; override let B.P = 2", "Default")]
    public async Task InterfaceOfTheLibraryThatJoinsMembers_NeedsOneImplementation(string members, string joining)
    {
        const string Library = """
            public interface A { func F(): String; let P: Int }
            public interface B { func F(): String = "B"; let P: Int }
            public interface J : A, B { override func F(): String; override let P: Int }
            public interface Default : A, B { override func F() = "Default"; override var P: Int get() = 0 }
            """;
        var classes = $$"""
            open class C : A { override func A.F() = "C"; override let A.P = 1 }; open class C2 : C(), B { {{members}} }
            """;
        var wrong = $"{classes}\nclass D : C2(), {joining}; func Main() {{ }}";
        var expected = $"SILK2198 2:7: 'D' does not implement '{joining}.F(): String' and '{joining}.P: Int'";
        AssertDiagnostics($"{wrong}\n{Library}", expected);
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, wrong, expected);
        await AssertRunsAsync(
            $$"""
            {{classes}}
            class D : C2(), {{joining}} { override func {{joining}}.F() = "D"; override let {{joining}}.P = 3 }
            func Main() { let d = D(); Print("${(d as {{joining}}).F()} ${(d as A).F()} ${(d as B).F()} ${(d as A).P} ${(d as B).P}") }
            """,
            "D D D 3 3\n",
            library.Options);
    }

    /// <summary>
    /// The same goes where the base classes are in the library, with and without an interface that the abstract one lists.
    /// </summary>
    [Theory]
    [InlineData("public open class C2 : C(), B { override func F() = \"C2\" }; public abstract class L : C2(), J", "class E : L()", "SILK2198 1:7: 'E' does not implement 'J.F(): String'")]
    [InlineData("public open class C2 : C(), B { override func B.F() = \"C2\" }; public abstract class L : C2(), J", "class E : L()", "SILK2198 1:7: 'E' does not implement 'J.F(): String'")]
    [InlineData("public open class C2 : C(), B { override func F() = \"C2\" }", "class E : C2(), J", "SILK2198 1:7: 'E' does not implement 'J.F(): String'")]
    [InlineData("public interface K : A { override func F(): String }; public open class C2 : C(), K { override func K.F() = \"C2\" }; public abstract class L : C2(), B { override func B.F() = \"L\" }", "class E : L(), J", "SILK2198 1:7: 'E' does not implement 'J.F(): String'")]
    [InlineData("public abstract class L : C(), J", "class E : L()", "SILK2198 1:7: 'E' does not implement 'J.F(): String'")]
    [InlineData("public abstract class L : C(), J", "class E : L() { override func F() = \"E\" }", "SILK2198 1:7: 'E' does not implement 'J.F(): String'; list 'J' to implement it with 'E.F'")]
    public void ClassesOfTheLibraryThatImplementMembersApart_NeedOneImplementation(string classes, string program, string expected)
    {
        var library = $$"""
            public interface A { func F(): Any }
            public interface B { func F(): String }
            public interface J : A, B { override func F(): String }
            public open class C : A { override func A.F(): Any = "C" }
            {{classes}}
            """;
        AssertDiagnostics($"{program}; func Main() {{ }}\n{library}", expected);
        using var compiled = new SilkLibrary("Lib", $"{library}\nfunc Main() {{ }}");
        AssertDiagnostics(compiled.Options, $"{program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// The error names an interface that the program can list, also where the library alone can use the one that joins the
    /// members. The member then runs for all of them.
    /// </summary>
    [Theory]
    [InlineData("public", "'J.F(): String'; list 'J' to implement it", "J")]
    [InlineData("internal", "'J.F(): String'; list 'A' to implement it", "A")]
    [InlineData("internal interface J2 : A, B { override func F(): String }; internal", "'J2.F(): String' and 'J.F(): String'; list 'A' to implement them", "A", ", J2")]
    public async Task MemberThatWouldImplementMembersOfTheLibrary_NeedsAnInterfaceThatTheProgramCanList(
        string visibility, string error, string toList, string alsoListed = "")
    {
        var library = $$"""
            public interface A { func F(): String }
            public interface B { func F(): String }
            {{visibility}} interface J : A, B { override func F(): String }
            public open class C : A, B { override func A.F() = "A"; override func B.F() = "B" }
            public abstract class L : C(), J{{alsoListed}}
            """;
        using var compiled = new SilkLibrary("Lib", $"{library}\nfunc Main() {{ }}");
        AssertDiagnostics(
            compiled.Options,
            "class D : L() { override func F() = \"D\" }; func Main() { }",
            $"SILK2198 1:7: 'D' does not implement {error} with 'D.F'");
        await AssertRunsAsync(
            $$"""
            class D : L(), {{toList}} { override func F() = "D" }
            func Main() { let d = D(); Print("${(d as A).F()} ${(d as B).F()}") }
            """,
            "D D\n",
            compiled.Options);
    }

    /// <summary>
    /// Only an <c>override</c> that would implement the members changes the error. The type of the member has to fit, and the
    /// class has to be able to use every interface that declares one of them first.
    /// </summary>
    [Theory]
    [InlineData("internal interface J : A, B { override func F(): String }; public abstract class L : C(), J", "5")]
    [InlineData("internal interface Z { func F(): String }; internal interface J : A, B, Z { override func F(): String }; public abstract class L : C(), J", "\"D\"")]
    [InlineData("public interface J : A, B { override func F(): String }; internal interface Z { func F(): String }; internal interface J2 : J, Z { override func F(): String }; public abstract class L : C(), J, J2", "\"D\"")]
    public void OverrideThatWouldNotImplementMembersOfTheLibrary_OverridesNothing(string joining, string value)
    {
        using var library = new SilkLibrary(
            "Lib",
            $$"""
            public interface A { func F(): String }
            public interface B { func F(): String }
            public open class C : A, B { override func A.F() = "A"; override func B.F() = "B" }
            {{joining}}
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            $"class D : L() {{ override func F() = {value} }}; func Main() {{ }}",
            "SILK2319 1:31: 'F' overrides nothing; 'C' implements 'A.F' explicitly");
    }

    /// <summary>
    /// A public member of a base class that is not from Silk is no second implementation: that class has the interface itself
    /// (rule 4.10.3).
    /// </summary>
    [Theory]
    [InlineData("public open class C : MemoryStream(), IDisposable, B { override func B.Dispose() { Print(\"B\") } }", "class D : C(), J")]
    [InlineData("public open class C : MemoryStream(), IDisposable", "open class C2 : C(), B { override func B.Dispose() { Print(\"B\") } }; class D : C2(), J")]
    [InlineData("public open class C : MemoryStream(), IDisposable, B { override func B.Dispose() { Print(\"B\") } }; public abstract class L : C(), J", "class D : L()")]
    public Task DotNetBaseClassOfTheLibrary_HasNoSecondImplementation(string classes, string program) => AssertRunsWithLibraryAsync(
        $$"""
        import System.IO
        public interface B { func Dispose() }
        public interface J : IDisposable, B { override func Dispose() }
        {{classes}}
        """,
        $$"""
        {{program}}
        func Main() { let d = D(); (d as J).Dispose(); (d as IDisposable).Dispose(); (d as B).Dispose() }
        """,
        "B\nB\nB\n");

    /// <summary>
    /// The same goes where an interface overrides the member of the .NET one, in whatever order the interfaces are listed.
    /// </summary>
    [Theory]
    [InlineData("O, B")]
    [InlineData("B, O")]
    [InlineData("IDisposable, O, B")]
    public Task DotNetBaseClassOfTheLibrary_HasNoSecondImplementationOfAnOverride(string joined) => AssertRunsWithLibraryAsync(
        """
        import System.IO
        public interface B { func Dispose() }
        public interface O : IDisposable { override func Dispose() }
        public open class C : MemoryStream(), O, B { override func B.Dispose() { Print("B") } }
        """,
        $$"""
        interface J : {{joined}} { override func Dispose() }
        class D : C(), J
        func Main() { let d = D(); (d as J).Dispose(); (d as IDisposable).Dispose(); (d as O).Dispose(); (d as B).Dispose() }
        """,
        "B\nB\nB\nB\n");

    /// <summary>
    /// Nor is a public member that an abstract class of the library inherits and that fits only a part of the members.
    /// </summary>
    [Theory]
    [InlineData("O, B")]
    [InlineData("A, O, B")]
    public Task MemberOfTheLibraryThatDoesNotFit_IsNoSecondImplementation(string joined) => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): Any }
        public interface B { func F(): String }
        public interface O : A { override func F(): String }
        public open class C { func F(): Any = "C" }
        public abstract class C1 : C(), O
        public abstract class C2 : C1(), B { override func B.F(): String = "C2" }
        """,
        $$"""
        interface J : {{joined}} { override func F(): String }
        class D : C2(), J
        func Main() { let d = D(); Print("${(d as J).F()} ${(d as A).F()} ${(d as B).F()} ${d.F()}") }
        """,
        "C2 C2 C2 C\n");

    /// <summary>
    /// The same goes for a property.
    /// </summary>
    [Fact]
    public Task DotNetBaseClassOfTheLibrary_HasNoSecondImplementationOfAProperty() => AssertRunsWithLibraryAsync(
        """
        public interface B { let Id: Int }
        public open class C : UserRecord(), IUserRecord, B { override let B.Id: Int = 9 }
        """,
        """
        interface J : IUserRecord, B { override let Id: Int }
        class D : C(), J
        func Main() { let d = D(); Print("${(d as IUserRecord).Id} ${(d as B).Id} ${(d as J).Id} ${d.Id}") }
        """,
        "9 9 9 3\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The public member of a class of the library comes before the explicit default for a part of the joined member (rule 4.11).
    /// </summary>
    [Fact]
    public Task PublicMemberOfTheLibraryForAPartOfAJoinedMember_ComesBeforeAnExplicitDefault() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(): String }
        public interface B { func F(): String }
        public interface J : A, B { override func F(): String }
        public interface I : A { override func A.F() = "I" }
        public abstract class C : I, B
        public open class C2 : C() { override func F() = "C2" }
        """,
        """
        class D : C2(), J
        func Main() { let d = D(); Print("${d.F()} ${(d as J).F()} ${(d as A).F()} ${(d as B).F()} ${(C2() as A).F()}") }
        """,
        "C2 C2 C2 C2 I\n");

    /// <summary>
    /// What a class of the library implements for one interface only is no implementation of another interface that a subclass
    /// lists, also where an abstract class of the library left the member out (rule 4.10.6).
    /// </summary>
    [Theory]
    [InlineData("public abstract class C0 : B; public open class C : C0(), B { override func B.F() = \"C\"; override let B.P = 1 }", "class D : C(), I")]
    [InlineData("public abstract class C0 : B; public open class C : C0(), B { override func B.F() = \"C\"; override let B.P = 1 }", "abstract class E : C(), I; class D : E()")]
    [InlineData("public abstract class C0 : B; public open class C : C0(), B { override func B.F() = \"C\"; override let B.P = 1 }", "open class E : C(); class D : E(), I")]
    [InlineData("public open class C : B { override func B.F() = \"C\"; override let B.P = 1 }", "class D : C(), I")]
    public Task ExplicitImplementationOfTheLibrary_LeavesTheDefaultOfAnotherInterface(string classes, string program) => AssertRunsWithLibraryAsync(
        $$"""
        public interface A { func F(): String; let P: Int }
        public interface B { func F(): String; let P: Int }
        public interface I : A { override func F() = "I"; override var P: Int get() = 2 }
        {{classes}}
        """,
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as A).F()} ${(d as B).F()} ${(d as I).F()} ${(d as A).P} ${(d as B).P} ${(d as I).P}") }
        """,
        "I C I 2 1 2\n");

    /// <summary>
    /// A public member of a class of the library implements one of a .NET interface for a subclass that lists the interface,
    /// also where the .NET base class of the library class implements that explicitly (rule 4.10.3).
    /// </summary>
    [Theory]
    [InlineData("open class C : Hermit(), CB { override func Dispose() { Print(\"C\") }; override let Target: String = \"C\" }", "class D : C(), CJ")]
    [InlineData("open class C : Hermit(), CB { override func Dispose() { Print(\"C\") }; override let Target: String = \"C\" }", "class D : C(), IDisposable, IGreeter, CB")]
    [InlineData("open class C : Hermit(), CB { override func Dispose() { Print(\"C\") }; override let Target: String = \"C\" }", "abstract class E : C(), CJ; class D : E()")]
    [InlineData("open class C0 : Hermit() { func Dispose() { Print(\"C\") }; let Target: String = \"C\" }; public open class C : C0(), CB", "class D : C(), CJ")]
    public Task PublicMemberOfTheLibrary_ComesBeforeTheExplicitOneOfItsDotNetBaseClass(string classes, string program) => AssertRunsWithLibraryAsync(
        $$"""
        public interface CB { func Dispose(); let Target: String }
        public interface CJ : IDisposable, IGreeter, CB { override func Dispose(); override let Target: String }
        public {{classes}}
        """,
        $$"""
        {{program}}
        func Main() {
            let d = D()
            (d as IDisposable).Dispose(); (d as CB).Dispose(); d.Dispose()
            Print("${(d as IGreeter).Target} ${(d as CB).Target} ${d.Target} ${(C() as IGreeter).Target}")
            (C() as IDisposable).Dispose()
        }
        """,
        "C\nC\nC\nC C C hermit\nhermit disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// Such a member must fit.
    /// </summary>
    [Theory]
    [InlineData("func Dispose(): Int = 5", "IDisposable", "Dispose")]
    [InlineData("let Target: Int = 5", "IGreeter", "Target")]
    public void PublicMemberOfTheLibraryThatDoesNotFit_IsReported(string member, string listed, string name)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            $"public open class C : Hermit() {{ {member} }}",
            $"import System; class D : C(), {listed}",
            $"SILK2225 1:31: 'D' cannot inherit both 'C.{name}' and '{listed}.{name}' because no return type fits both");

    /// <summary>
    /// One of a class of Silk above the .NET class does not come before it: the .NET class has the interface and keeps its
    /// implementation, which is no second one of a joined member either.
    /// </summary>
    [Fact]
    public async Task MemberOfSilkAboveADotNetClass_LeavesTheImplementationOfThatClass()
    {
        using var above = new SilkLibrary("Above", "public open class C0 { open func Work(hours: Int) = \"C0\"; let Target = \"C0\" }; func Main() { }", TestReferences.WithLibrary);
        using var dotNet = SilkLibrary.OfAnotherLanguage(
            "DotNet",
            "public open class K : C0(), IWorker, IGreeter { override func IWorker.Work(hours: Int) = \"K\"; override let IGreeter.Target = \"K\" }; func Main() { }",
            above.Options);
        await AssertRunsWithLibraryAsync(
            $"{JoinsWithDotNet}\npublic open class C : K(), IWorker, B {{ override func B.Work(hours: Int) = \"C\" }}",
            """
            class D : K(), IWorker, IGreeter
            class E : C(), J
            func Main() { Print("${(D() as IWorker).Work(1)} ${(D() as IGreeter).Target} ${(E() as IWorker).Work(1)} ${(E() as B).Work(1)} ${(E() as J).Work(1)}") }
            """,
            "K K C C C\n",
            dotNet.Options);
    }

    /// <summary>
    /// A class of Visual Basic names the public method that implements a member of an interface, which can have another name.
    /// </summary>
    [Theory]
    [InlineData("Work")]
    [InlineData("Labor", "SILK2198 1:7: 'D' does not implement 'J.Work(Int): String'")]
    public async Task DotNetClassThatNamesAPublicImplementation_HasASecondOneOnlyIfItIsAnother(string implementing, params string[] errors)
    {
        // Silk only names private methods, so the row gets the public one instead.
        var assembly = CompileToBytes(
            """
            public open class K : IWorker {
                override func IWorker.Work(hours: Int) = "explicit"
                open func Work(hours: Int) = "work"
                open func Labor(hours: Int) = "labor"
            }
            func Main() { }
            """,
            "DotNet",
            TestReferences.WithLibrary);
        using (var peReader = new PEReader([.. assembly]))
        {
            var reader = peReader.GetMetadataReader();
            var type = reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(type => reader.StringComparer.Equals(type.Name, "K"));
            var method = type.GetMethods().Single(handle => reader.StringComparer.Equals(reader.GetMethodDefinition(handle).Name, implementing));
            var row = MetadataTokens.GetRowNumber(Assert.Single(type.GetMethodImplementations())) - 1;
            var offset = peReader.PEHeaders.MetadataStartOffset + reader.GetTableMetadataOffset(TableIndex.MethodImpl) + row * reader.GetTableRowSize(TableIndex.MethodImpl);
            BinaryPrimitives.WriteUInt16LittleEndian(assembly.AsSpan(offset + sizeof(ushort)), (ushort)CodedIndex.MethodDefOrRef(method));
        }

        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", assembly, TestReferences.WithLibrary);
        var library = $"{JoinsWithDotNet}\npublic open class C : K(), B";
        if (errors.Length > 0)
        {
            LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(dotNet.Options, library, "class D : C(), J", errors);
            return;
        }

        await AssertRunsWithLibraryAsync(
            library,
            """
            class D : C(), J
            func Main() { let d = D(); Print("${(d as IWorker).Work(1)} ${(d as B).Work(1)} ${(d as J).Work(1)}") }
            """,
            "work work work\n",
            dotNet.Options);
    }

    /// <summary>
    /// A method that a C# class overrides is still the one that implements the interface.
    /// </summary>
    [Fact]
    public Task MethodOfADotNetBaseClassThatIsOverridden_ImplementsTheJoinedMembers() => AssertRunsWithLibraryAsync(
        $"{JoinsWithDotNet}\npublic open class C : BusyWorker(), B",
        """
        class D : C(), J
        func Main() { let d = D(); Print("${(d as IWorker).Work(1)} ${(d as B).Work(1)} ${(d as J).Work(1)}") }
        """,
        "busy 1 busy 1 busy 1\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A .NET base class can implement a member of its own interface explicitly, and a like one of an interface that only a
    /// class of Silk lists with a public member. A class that joins the two must implement them again, also if it is the first
    /// to list that interface (rule 4.10.6).
    /// </summary>
    [Theory]
    [InlineData("public open class C : OpenWorker(), B", "class D : C(), J", "J.Work(Int): String")]
    [InlineData("public open class C : Worker(), B", "class D : C(), J", "J.Work(Int): String")]
    [InlineData("public open class C : ListedWorker(), B", "class D : C(), J", "J.Work(Int): String")]
    [InlineData("public open class C : HidingWorker(), B", "class D : C(), J", "J.Work(Int): String")]
    [InlineData("public open class C : OpenWorker(), IWorker, B", "class D : C(), Default", "Default.Work(Int): String")]
    [InlineData("public open class C : OpenHost(), PB", "class D : C(), PJ", "PJ.Target: String")]
    [InlineData("public open class C : OpenWorker(), B; public abstract class E : C(), J", "class D : E()", "J.Work(Int): String")]
    [InlineData("public open class E : OpenWorker() { override func Work(hours: Int) = \"E\" }; public open class C : E(), IWorker, B { override func B.Work(hours: Int) = \"C\" }", "class D : C(), J", "J.Work(Int): String")]
    [InlineData("", "class D : OpenWorker(), J", "J.Work(Int): String")]
    [InlineData("", "class D : Worker(), J", "J.Work(Int): String")]
    [InlineData("", "class D : HidingWorker(), J", "J.Work(Int): String")]
    [InlineData("", "class D : OpenWorker(), IWorker, B, J", "J.Work(Int): String")]
    [InlineData("", "class D : OpenWorker(), Default", "Default.Work(Int): String")]
    [InlineData("", "class D : OpenHost(), PJ", "PJ.Target: String")]
    [InlineData("", "class D : OpenHost(), PDefault", "PDefault.Target: String")]
    [InlineData("public interface G { let Greeting: String }; public interface GJ : IGreeter, G { override let Greeting: String }", "class D : Sleeper(), GJ", "GJ.Greeting: String")]
    [InlineData("public interface BA { func Work(hours: Int): Any }; public interface JA : IWorker, BA { override func Work(hours: Int): String }", "class D : OpenWorker(), JA", "JA.Work(Int): String")]
    [InlineData("", "class D : LoyalWorker(), J", "J.Work(Int): String")]
    [InlineData("", "class D : Muffler(), VJ", "VJ.Volume: Int")]
    [InlineData("", "class D : Muffler(), VDefault", "VDefault.Volume: Int")]
    [InlineData("public abstract class C : Muffler(), VJ", "class D : C()", "VJ.Volume: Int")]
    [InlineData("public interface CB { func Clone(): Any }; public interface CJ : System.ICloneable, CB { override func Clone(): Any }", "class D : System.Xml.XmlDocument(), CJ", "CJ.Clone(): Any")]
    [InlineData("", "abstract class E : OpenWorker(), J; class D : E()", "J.Work(Int): String", "1:43")]
    [InlineData("public abstract class C : OpenWorker(), J", "class D : C()", "J.Work(Int): String")]
    [InlineData("public open class C : OpenWorker(), Again", "class D : C(), J", "J.Work(Int): String")]
    public void DotNetBaseClassThatImplementsMembersApart_NeedsOneImplementation(string classes, string program, string member, string position = "1:7")
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary, $"{JoinsWithDotNet}\n{classes}", program, $"SILK2198 {position}: 'D' does not implement '{member}'");

    /// <summary>
    /// So must a class with an explicit default for one of the joined members, also if the .NET base class has no public member
    /// like them. .NET would run the default for one and the explicit implementation of the base class for the other.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Hermit(), PX")]
    [InlineData("public open class C : Hermit()", "class D : C(), PX")]
    [InlineData("public open class C : Hermit(), IGreeter", "class D : C(), PX")]
    [InlineData("public abstract class C : Hermit(), PX", "class D : C()")]
    [InlineData("", "abstract class E : Hermit(), PX; class D : E()", "1:40")]
    [InlineData("public open class C : Hermit() { private let Target = \"C\" }", "class D : C(), PX")]
    [InlineData("", "class D : Hermit(), HX", "1:7", "HJ.Dispose()")]
    [InlineData("public open class C : Hermit()", "class D : C(), HX", "1:7", "HJ.Dispose()")]
    [InlineData("public open class C : Hermit(), IDisposable", "class D : C(), HX", "1:7", "HJ.Dispose()")]
    [InlineData("public abstract class C : Hermit(), AX { open let Target: Any = 1 }", "class D : C()", "1:7", "AJ.Target: String")]
    [InlineData("public abstract class C : Hermit(), AX { let Target: Any = 1 }", "class D : C(), AX", "1:7", "AJ.Target: String")]
    [InlineData("public abstract class C : Hermit(), SX { let Target = \"C\" }", "class D : C()", "1:7", "SJ.Target: String")]
    [InlineData("public abstract class C : Hermit(), SX { open let Target = \"C\" }", "class D : C()", "1:7", "SJ.Target: String")]
    public void ExplicitDefaultBesideAnExplicitMemberOfDotNet_NeedsOneImplementation(
        string classes, string program, string position = "1:7", string member = "PJ.Target: String")
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary, $"{JoinsWithDotNet}\n{classes}", program, $"SILK2198 {position}: 'D' does not implement '{member}'");

    /// <summary>
    /// The class is not reported where the explicit default has an error, or for a method that .NET would take for the getter.
    /// </summary>
    [Theory]
    [InlineData("override var PB.Target: Int get() = 1", "class D : Hermit(), I", "SILK2126 3:44: 'Target' returns 'Int', but 'PB.Target' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override var PB.Target: String get() = \"I\"", "open class C : Hermit() { open func get_Target() = \"C\" }; class D : C(), I", "SILK2330 2:74: The method 'C.get_Target' cannot implement the getter of 'IGreeter.Target'; implement the property explicitly, as 'override let IGreeter.Target'")]
    public void ExplicitDefaultBesideAnotherError_IsNotReportedToo(string member, string program, string error) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $$"""
        import System
        {{program}}
        interface I : PJ { {{member}} }
        func Main() { }
        {{JoinsWithDotNet}}
        """,
        error);

    /// <summary>
    /// An implementation in a class of Silk is for all the joined members.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Hermit(), PX, HX { override let Target = \"D\"; override func Dispose() { Print(\"D\") } }")]
    [InlineData("", "class D : Hermit(), PX, HX { override let PB.Target = \"D\"; override func HB.Dispose() { Print(\"D\") } }")]
    [InlineData("public open class C : Hermit()", "class D : C(), PX, HX { override let Target = \"D\"; override func Dispose() { Print(\"D\") } }")]
    [InlineData("public open class C : Hermit(), IGreeter, IDisposable { override let IGreeter.Target = \"D\"; override func IDisposable.Dispose() { Print(\"D\") } }", "class D : C(), PX, HX")]
    [InlineData("public abstract class C : Hermit(), PX, HX", "class D : C() { override let Target = \"D\"; override func Dispose() { Print(\"D\") } }")]
    public Task MemberOfSilkBesideAnExplicitDefault_ImplementsTheJoinedMembers(string classes, string program) => AssertRunsWithLibraryAsync(
        $"{JoinsWithDotNet}\n{classes}",
        $$"""
        {{program}}
        func Main() {
            let d = D()
            Print("${(d as IGreeter).Target} ${(d as PB).Target} ${(d as PJ).Target}")
            (d as IDisposable).Dispose(); (d as HB).Dispose(); (d as HJ).Dispose()
        }
        """,
        "D D D\nD\nD\nD\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// Such a default runs for all the joined members if the .NET base class leaves its own to the interface.
    /// </summary>
    [Fact]
    public Task ExplicitDefaultForAMemberThatDotNetLeavesOut_ImplementsTheJoinedMembers() => AssertRunsWithLibraryAsync(
        """
        public interface B { let Greeting: String }
        public interface J : IGreeter, B { override let Greeting: String }
        public interface X : J { override var B.Greeting: String get() = "X" }
        """,
        """
        class D : Hermit(), X
        func Main() { let d = D(); Print("${(d as IGreeter).Greeting} ${(d as B).Greeting} ${(d as J).Greeting}") }
        """,
        "X X X\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An explicit default runs beside the explicit member of the .NET base class if no interface joins the two, and not at all if it
    /// is only for the member that the base class implements.
    /// </summary>
    [Theory]
    [InlineData("public interface I : IGreeter, PB { override var PB.Target: String get() = \"I\" }", "class D : Hermit(), I", "hermit I\n")]
    [InlineData("public interface I : IGreeter { override var IGreeter.Target: String get() = \"I\" }", "class D : Hermit(), I, PB { override let PB.Target = \"D\" }", "hermit D\n")]
    public Task ExplicitDefaultThatJoinsNothing_RunsBesideAnExplicitMemberOfDotNet(string interfaces, string program, string output) => AssertRunsWithLibraryAsync(
        $"{JoinsWithDotNet}\n{interfaces}",
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as IGreeter).Target} ${(d as PB).Target}") }
        """,
        output,
        TestReferences.WithLibrary);

    /// <summary>
    /// A member of a class of Silk then implements them all, also where that class is a base class.
    /// </summary>
    [Theory]
    [InlineData("open class C : OpenWorker(), B", "class D : C(), J { override func Work(hours: Int) = \"D\" }")]
    [InlineData("open class C : Worker(), B", "class D : C(), J { override func J.Work(hours: Int) = \"D\" }")]
    [InlineData("open class C : OpenWorker(), B { override func Work(hours: Int) = \"D\" }", "class D : C(), J")]
    [InlineData("open class C : OpenWorker(), B { override func B.Work(hours: Int) = \"D\" }", "class D : C(), J")]
    [InlineData("abstract class C : OpenWorker(), J", "class D : C() { override func Work(hours: Int) = \"D\" }")]
    [InlineData("open class C : OpenWorker()", "class D : C(), J { override func J.Work(hours: Int) = \"D\" }")]
    [InlineData("open class C : OpenWorker() { override func Work(hours: Int) = \"D\" }", "class D : C(), J")]
    [InlineData("open class C : OpenWorker(), IWorker { override func IWorker.Work(hours: Int) = \"D\" }", "class D : C(), J")]
    public Task MethodOfSilk_ImplementsWhatADotNetBaseClassImplementsApart(string classes, string program) => AssertRunsWithLibraryAsync(
        $"{JoinsWithDotNet}\npublic {classes}",
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as IWorker).Work(1)} ${(d as B).Work(1)} ${(d as J).Work(1)}") }
        """,
        "D D D\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The same goes for a property.
    /// </summary>
    [Theory]
    [InlineData("open class C : OpenHost()", "class D : C(), PJ { override let Target = \"D\" }")]
    [InlineData("open class C : OpenHost(), PB", "class D : C(), PJ { override let Target = \"D\" }")]
    [InlineData("open class C : OpenHost(), PB { override let Target = \"D\" }", "class D : C(), PJ")]
    [InlineData("open class C : OpenHost(), PB { override let PB.Target = \"D\" }", "class D : C(), PJ")]
    public Task PropertyOfSilk_ImplementsWhatADotNetBaseClassImplementsApart(string classes, string program) => AssertRunsWithLibraryAsync(
        $"{JoinsWithDotNet}\npublic {classes}",
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as IGreeter).Target} ${(d as PB).Target} ${(d as PJ).Target}") }
        """,
        "D D D\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A public member of the .NET base class that implements the member of its own interface implements the joined ones too, and
    /// an interface that overrides the member without another one to join has nothing apart.
    /// </summary>
    [Theory]
    [InlineData("class D : BusyWorker(), J", "IWorker", "B", "busy 1 busy 1\n")]
    [InlineData("class D : BusyWorker(), Default", "B", "Default", "busy 1 busy 1\n")]
    [InlineData("class D : OpenWorker(), Again", "IWorker", "Again", "explicit 1 explicit 1\n")]
    public Task DotNetBaseClassWithOneImplementation_KeepsIt(string program, string first, string second, string output) => AssertRunsWithLibraryAsync(
        JoinsWithDotNet,
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as {{first}}).Work(1)} ${(d as {{second}}).Work(1)}") }
        """,
        output,
        TestReferences.WithLibrary);

    /// <summary>
    /// The C# compiler emits an explicit implementation that only calls the public member where .NET would not match that one
    /// itself. It is no second implementation, and neither is one written like it.
    /// </summary>
    [Theory]
    [InlineData("", "class D : FrankWorker(), J", "(d as IWorker).Work(1)", "(d as B).Work(1)", "frank 1 frank 1\n")]
    [InlineData("", "class D : Loudspeaker(), VJ", "(d as IVolume).Volume", "(d as VB).Volume", "3 3\n")]
    [InlineData("", "class D : RelistedOverloadedWorker(), J", "(d as IWorker).Work(1)", "(d as B).Work(1)", "overloaded 1 overloaded 1\n")]
    [InlineData("", "class D : RelistedWorker(), J", "(d as IWorker).Work(1)", "(d as B).Work(1)", "hiding 1 hiding 1\n")]
    [InlineData("public open class C : RelistedWorker(), B", "class D : C(), J", "(d as IWorker).Work(1)", "(d as B).Work(1)", "hiding 1 hiding 1\n")]
    [InlineData(
        "public interface MB { func Add(a: Int, b: Int, c: Int, d: Int): Int }; public interface MJ : IAdder, MB { override func Add(a: Int, b: Int, c: Int, d: Int): Int }",
        "class D : RelistedAdder(), MJ", "(d as IAdder).Add(1, 2, 3, 4)", "(d as MB).Add(1, 2, 3, 4)", "1234 1234\n")]
    [InlineData(
        "public interface CB { let IsRunning: Bool }; public interface CJ : IRunning, CB { override let IsRunning: Bool }",
        "class D : Runner(), CJ", "(d as IRunning).IsRunning", "(d as CB).IsRunning", "false false\n")]
    public Task ExplicitMemberOfDotNetThatCallsThePublicOne_IsNoSecondImplementation(string classes, string program, string first, string second, string output)
        => AssertRunsWithLibraryAsync(
            $"{JoinsWithDotNet}\n{classes}",
            $$"""
            {{program}}
            func Main() { let d = D(); Print("${{{first}}} ${{{second}}}") }
            """,
            output,
            TestReferences.WithLibrary);

    /// <summary>
    /// F# puts a <c>tail.</c> prefix before such a call in a release build.
    /// </summary>
    [Fact]
    public async Task ExplicitMemberOfDotNetWithATailCallOfThePublicOne_IsNoSecondImplementation()
    {
        // Silk emits no such call, so it replaces the code of the explicit method, which is longer.
        var assembly = CompileToBytes(
            """
            public open class K : IWorker {
                override func IWorker.Work(hours: Int) = Work(hours + hours + hours + hours)
                open func Work(hours: Int) = "work $hours"
            }
            func Main() { }
            """,
            "DotNet",
            TestReferences.WithLibrary);
        using (var peReader = new PEReader([.. assembly]))
        {
            var reader = peReader.GetMetadataReader();
            var type = reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(type => reader.StringComparer.Equals(type.Name, "K"));
            var called = type.GetMethods().Single(handle => reader.StringComparer.Equals(reader.GetMethodDefinition(handle).Name, "Work"));
            var row = reader.GetMethodImplementation(Assert.Single(type.GetMethodImplementations()));
            var address = reader.GetMethodDefinition((MethodDefinitionHandle)row.MethodBody).RelativeVirtualAddress;
            var section = peReader.PEHeaders.SectionHeaders[peReader.PEHeaders.GetContainingSectionIndex(address)];
            var body = assembly.AsSpan(address - section.VirtualAddress + section.PointerToRawData);

            byte[] code = [0x02, 0x03, 0xFE, 0x14, 0x6F, 0, 0, 0, 0, 0x2A]; // ldarg.0, ldarg.1, tail. callvirt, ret
            BinaryPrimitives.WriteInt32LittleEndian(code.AsSpan(5), MetadataTokens.GetToken(called));
            // The header of a small method is one byte: the size, and 2 in the last two bits (ECMA-335 II.25.4.2).
            Assert.Equal(2, body[0] & 3);
            Assert.InRange(body[0] >> 2, code.Length, int.MaxValue);
            body[0] = (byte)(code.Length << 2 | 2);
            code.CopyTo(body[1..]);
        }

        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", assembly, TestReferences.WithLibrary);
        await AssertRunsWithLibraryAsync(
            JoinsWithDotNet,
            """
            class D : K(), J
            func Main() { let d = D(); Print("${(d as IWorker).Work(1)} ${(d as B).Work(1)}") }
            """,
            "work 1 work 1\n",
            dotNet.Options);
    }

    /// <summary>
    /// An error in a joined member or in the override that joins them is the only one: what implements them is not known.
    /// </summary>
    [Theory]
    [InlineData("OpenWorker", "interface B { func Work(hours: Int): String }; interface N : IWorker, B { override func Work(hours: Int) = Nope() }", "SILK2002 2:108: The function 'Nope' does not exist")]
    [InlineData("OpenWorker", "interface B { func Work(hours: Int): Nope }; interface N : IWorker, B { override func Work(hours: Int): String }", "SILK2014 2:38: The type 'Nope' could not be found")]
    [InlineData("Muffler", "interface B { let Volume: Int }; interface N : IVolume, B { override let Volume: Int }", "SILK2211 2:74: Property 'Volume' must have a setter because 'IVolume.Volume' has one")]
    public void JoinedMemberWithAnError_IsNotReportedAsMissing(string baseClass, string interfaces, string error) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $$"""
        import System
        {{interfaces}}
        class D : {{baseClass}}(), N
        open class C : {{baseClass}}(), B
        class E : C(), N
        func Main() { }
        """,
        error);

    /// <summary>
    /// Nothing is left out where another interface or the abstract class of the library implements what an override without a
    /// body overrides.
    /// </summary>
    [Fact]
    public Task OverrideWithoutABody_IsImplementedFurtherDownInTheLibrary() => AssertRunsWithLibraryAsync(
        """
        public interface T { func F(): Any = "T"; let P: Any }
        public interface J : T { override func F(): String; override let P: String }
        public interface K : J { override func F(): String = "K"; override var P: String get() = "KP" }
        public interface L : J { override func J.F(): String = "L"; override var J.P: String get() = "LP" }
        public interface J2 : T { override func F(): String; override let P: String }
        public interface Joined : J, J2 { override func F(): String = "joined"; override var P: String get() = "joinedP" }
        public interface Copied : ICloneable { override func Clone(): String }
        public interface CopiedK : Copied { override func Clone() = "copy" }
        public abstract class OfK : K, CopiedK
        public abstract class OfL : L
        public abstract class OfJoined : Joined
        public abstract class Own : J { override func T.F(): String = "own"; override let P: String = "ownP" }
        """,
        """
        class A : OfK()
        class B : OfL()
        class C : OfJoined()
        class D : Own()
        func Show(j: J) { Print("${j.F()} ${j.P}") }
        func Main() { Show(A()); Show(B()); Show(C()); Show(D()); Print((A() as Copied).Clone()) }
        """,
        """
        K KP
        L LP
        joined joinedP
        own ownP
        copy

        """);

    /// <summary>
    /// .NET does not match the accessors of a class with an override in an interface, only with what it overrides, whose type is
    /// another one here (rule 4.10.7).
    /// </summary>
    [Fact]
    public Task AccessorNamedLikeAnOverrideOfTheLibrary_IsApartFromIt() => AssertRunsWithLibraryAsync(
        """
        public interface A { func get_X(): Any = "A" }
        public interface I : A { override func get_X(): String = "I" }
        public abstract class B : I
        """,
        """
        open class C : B() { open let X: String = "C" }
        class D : B(), A { override func get_X() = "D" }
        func Show(a: A, i: I) { Print("${a.get_X()} ${i.get_X().Length}") }
        func Main() { let c = C(); Show(c, c); Print(c.X); let d = D(); Show(d, d) }
        """,
        """
        I 1
        C
        D 1

        """);

    /// <summary>
    /// An explicit implementation in an interface of the library keeps running beside a member of the other kind below an
    /// abstract class (rule 4.10.7), whether that is an accessor or a method.
    /// </summary>
    [Fact]
    public Task MemberOfTheOtherKindBelowAnAbstractClass_LeavesTheExplicitImplementation() => AssertRunsWithLibraryAsync(
        """
        public interface A { func get_X(): Int = 1 }
        public interface J : A { override func A.get_X(): Int = 3 }
        public abstract class OfJ : J
        public interface P { var Y: Int get() = 1 set(v) { Print("P $v") } }
        public interface Q : P { override var P.Y: Int get() = 4 set(v) { Print("Q $v") } }
        public abstract class OfQ : Q
        """,
        """
        open class C : OfJ() { open let X: Int = 9 }
        class Below : C() { override let X: Int = 10 }
        class Again : C(), A
        open class D : OfQ() { open func get_Y(): Int = 9; open func set_Y(value: Int) { Print("D $value") } }
        func Main() {
            Print("${(C() as A).get_X()} ${(Below() as A).get_X()} ${(Again() as A).get_X()} ${Below().X}")
            let p: P = D()
            p.Y = 5
            Print("${p.Y} ${D().get_Y()}")
        }
        """,
        """
        3 3 3 10
        Q 5
        4 9

        """);

    /// <summary>
    /// The setter that an override adds is not left out either where a further interface has a default for it.
    /// </summary>
    [Fact]
    public Task SetterWithoutABody_IsImplementedFurtherDownInTheLibrary() => AssertRunsWithLibraryAsync(
        """
        public interface T { let P: Int }
        public interface M : T { override var P: Int }
        public interface K : M { override var P: Int get() = 1 set(v) { Print("K $v") } }
        public interface L : M { override var M.P: Int get() = 2 set(v) { Print("L $v") } }
        public abstract class OfK : K
        public abstract class OfL : L
        """,
        """
        class A : OfK()
        class B : OfL()
        func Set(m: M) { m.P = 5; Print(m.P) }
        func Main() { Set(A()); Set(B()) }
        """,
        """
        K 5
        1
        L 5
        2

        """);

    /// <summary>
    /// A property of C# that may be null has another type than one that is never null, so with a setter neither fits both
    /// (rule 4.9.1). Without one, the one that is never null does. Two that may be null have the same type.
    /// </summary>
    [Theory]
    [InlineData("func F(label: IAnyLabel) = label.Note + label.Label",
        "SILK2227 1:62: 'Label' is ambiguous between 'IFixedLabel.Label' and 'IOptionalLabel.Label'; convert the value to one of these interfaces first")]
    [InlineData("func F(label: IAnyLabel) { label.Label = \"a\" }",
        "SILK2227 1:49: 'Label' is ambiguous between 'IFixedLabel.Label' and 'IOptionalLabel.Label'; convert the value to one of these interfaces first")]
    // Only the read is wrong.
    [InlineData("func F(labels: IOptionalLabels) { labels.Label = \"a\"; Print(labels.Label) }",
        "SILK2089 1:83: 'IOptionalLabel.Label' may return null, and nullable values are not yet supported by the compiler")]
    public void PropertyThatMayBeNullInAnotherInterface_IsAmbiguousWithASetter(string program, params string[] expected)
        => AssertDiagnostics(TestReferences.WithLibrary, $"import System; {program}; func Main() {{ }}", expected);

    /// <summary>
    /// A member of C# that may be null does not implement one of Silk, which is never null (rule 4.10.3), also where .NET would
    /// take it. It wins over a default all the same (rule 4.11).
    /// </summary>
    [Theory]
    [InlineData("class C : SilentTape(), Player", "SILK2198 1:22: 'C' does not implement 'Player.Play(): String' and 'Player.Title: String'")]
    [InlineData("class C : SilentTape(), Titled", "SILK2198 1:22: 'C' does not implement 'Titled.Title: String'")]
    [InlineData("class C : SilentTape(), Playing", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : SilentTape(), Played", "SILK2198 1:22: 'C' does not implement 'Played.Play(): String'")]
    [InlineData("interface Own : Player { override func Play(): String }; class C : SilentTape(), Own",
        "SILK2198 1:79: 'C' does not implement 'Own.Play(): String' and 'Player.Title: String'")]
    [InlineData("abstract class B : SilentTape(), Playing; class C : B()", "SILK2198 1:64: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : Wire(), Tagged", "SILK2198 1:22: 'C' does not implement 'Tagged.Tag(): String'")]
    [InlineData("class C : Rope(), Cored", "SILK2068 1:34: 'Cable.Core' needs generic types, which is not yet supported by the compiler")]
    // The interface overrides a member of C# that says nothing about null, which the C# base class may have too.
    [InlineData("class C : SilentTape(), Strict", "SILK2198 1:22: 'C' does not implement 'Strict.Play(): String'")]
    [InlineData("class C : SilentTape(), StrictDefault", "SILK2198 1:22: 'C' does not implement 'StrictDefault.Play(): String'")]
    [InlineData("class C : UnmarkedPlayer(), Strict", "SILK2198 1:22: 'C' does not implement 'Strict.Play(): String'")]
    [InlineData("class C : SilentRadio(), Strict", "SILK2198 1:22: 'C' does not implement 'Strict.Play(): String'")]
    [InlineData("class C : SilentRadio(), StrictDefault", "SILK2198 1:22: 'C' does not implement 'StrictDefault.Play(): String'")]
    // Another interface implements the member explicitly.
    [InlineData("class C : SilentTape(), PlayingFor", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : MutedFor()", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : MutedFor(), PlayingFor", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : Muted(), PlayingFor", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    // An abstract class of the library leaves the member to its subclasses.
    [InlineData("class C : MutedRadio()", "SILK2198 1:22: 'C' does not implement 'Strict.Play(): String'")]
    [InlineData("class C : Muted()", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : Muted(), Playing", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : Muted(), Player", "SILK2198 1:22: 'C' does not implement 'Player.Play(): String' and 'Player.Title: String'")]
    [InlineData("class C : MutedTwice()", "SILK2198 1:22: 'C' does not implement 'Playing.Play(): String'")]
    [InlineData("class C : MutedTitle()", "SILK2198 1:22: 'C' does not implement 'Titled.Title: String'")]
    [InlineData("class C : MutedDefault()", "SILK2198 1:22: 'C' does not implement 'Played.Play(): String'")]
    [InlineData("class C : MutedOfDotNet()", "SILK2198 1:22: 'C' does not implement 'IPlayer.Play(): String' and 'IPlayer.Title: String'")]
    [InlineData("class C : MutedStrict()", "SILK2198 1:22: 'C' does not implement 'Strict.Play(): String'")]
    // The C# base class has the interface, but leaves the member to its default.
    [InlineData("class C : MutedGreeter()", "SILK2198 1:22: 'C' does not implement 'Greeter.Greeting: String'")]
    [InlineData("class C : MutedGreeter(), Greeter", "SILK2198 1:22: 'C' does not implement 'Greeter.Greeting: String'")]
    [InlineData("class C : MutedRope()", "SILK2068 1:22: 'Cable.Core' needs generic types, which is not yet supported by the compiler")]
    public void MemberOfDotNetThatMayBeNull_DoesNotImplementOneOfTheLibrary(string program, string expected)
    {
        const string Library = """
            public interface Playing { func Play(): String }
            public interface Titled { let Title: String }
            public interface Player : Playing { override func Play(): String; var Title: String }
            public interface Played { func Play(): String = "default" }
            public interface Tagged { func Tag(): String }
            public interface Cored { let Core: String }
            public interface Strict : IUnmarkedPlayer { override func Play(): String }
            public interface StrictDefault : IUnmarkedPlayer { override func Play(): String = "default" }
            public abstract class Muted : SilentTape(), Playing
            public abstract class MutedTwice : Muted()
            public abstract class MutedTitle : SilentTape(), Titled
            public abstract class MutedDefault : SilentTape(), Played
            public abstract class MutedOfDotNet : SilentTape(), IPlayer
            public abstract class MutedStrict : SilentTape(), Strict
            public abstract class MutedRope : Rope(), Cored
            public interface Greeter : IGreeter { override let Greeting: String }
            public abstract class MutedGreeter : Mute(), Greeter
            public abstract class MutedRadio : SilentRadio(), Strict
            public interface PlayingFor : Playing { override func Playing.Play() = "for" }
            public abstract class MutedFor : SilentTape(), PlayingFor
            """;
        AssertDiagnostics(TestReferences.WithLibrary, $"import System; {program}; func Main() {{ }}\n{Library}", expected);
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        AssertDiagnostics(library.Options, $"import System; {program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// An abstract class of C# that extends one of the library leaves the member to its subclasses, too, also beside a default.
    /// </summary>
    [Theory]
    [InlineData("func Play(): String")]
    [InlineData("func Play(): String = \"default\"")]
    public void MemberOfDotNetThatMayBeNull_IsLeftOutByAClassBetween(string member)
    {
        using var library = new SilkLibrary(
            "Lib",
            $"import System; public interface Playing {{ {member} }}; public abstract class Muted : SilentTape(), Playing; func Main() {{ }}",
            TestReferences.WithLibrary);
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public abstract class Between : Muted(); func Main() { }", library.Options);
        AssertDiagnostics(between.Options, "class C : Between(); func Main() { }", "SILK2198 1:7: 'C' does not implement 'Playing.Play(): String'");
    }

    /// <summary>
    /// A C# class that has the interface keeps its implementation where another hides that with a member that may be null, also
    /// below an abstract class of the library that lists the interface again.
    /// </summary>
    [Fact]
    public Task MemberOfDotNetThatMayBeNull_DoesNotReplaceTheOneThatItHides() => AssertRunsWithLibraryAsync(
        """
        public interface Strict : IUnmarkedPlayer { override func Play(): String; override let Track: String }
        public abstract class Listed : HiddenRadio(), Strict
        public abstract class Unmarked : HiddenRadio(), IUnmarkedPlayer
        """,
        """
        class A : Listed()
        class B : Listed(), Strict
        class C : Unmarked(), Strict
        func Show(s: Strict) = Print("${s.Play()} ${s.Track}")
        func Main() {
            Show(A() as Strict)
            Show(B())
            Show(C())
        }
        """,
        """
        UnmarkedRadio.Play UnmarkedRadio.Track
        UnmarkedRadio.Play UnmarkedRadio.Track
        UnmarkedRadio.Play UnmarkedRadio.Track

        """,
        TestReferences.WithLibrary);

    /// <summary>
    /// A class can implement such a member explicitly. One that says it is not null implements it, and so does the .NET base
    /// class that has the interface itself, whatever its other members say.
    /// </summary>
    [Fact]
    public Task MemberOfDotNetThatMayBeNull_LeavesTheOneOfTheLibraryToTheClass() => AssertRunsWithLibraryAsync(
        """
        public interface Player { func Play(): String; var Title: String }
        public interface Played : IPlayer { override func Play(): String }
        public interface Strict : IUnmarkedPlayer { override func Play(): String }
        public abstract class Muted : SilentTape(), Player
        """,
        """
        class A : SilentTape(), Player {
            override func Player.Play() = "A.Play"
            override var Player.Title: String = "A.Title"
        }
        abstract class B : SilentTape(), Player
        class C : B(), Player {
            override func Player.Play() = "C.Play"
            override var Player.Title: String = "C.Title"
        }
        class D : LabelledTape(), Player
        class E : SilentPlayer(), Played
        class F : Muted(), Player {
            override func Player.Play() = "F.Play"
            override var Player.Title: String = "F.Title"
        }
        class G : UnmarkedPlayer(), Strict { override func Strict.Play() = "G.Play" }
        func Show(p: Player) = Print("${p.Play()} ${p.Title}")
        func Main() {
            Show(A())
            Show(C())
            Show(D())
            let e = E() as Played
            Print("${e.Play()} ${e.Title} ${(e as IPlayer).Play()}")
            Show(F())
            Print("${(G() as Strict).Play()} ${(G() as IUnmarkedPlayer).Play()}")
        }
        """,
        """
        A.Play A.Title
        C.Play C.Title
        LabelledTape.Play LabelledTape.Title
        SilentPlayer.Play SilentPlayer.Title SilentPlayer.Play
        F.Play F.Title
        G.Play G.Play

        """,
        TestReferences.WithLibrary);

    /// <summary>
    /// A member of C# that may be null still implements one that may be null too, says nothing about it or is only assigned. A
    /// <c>T?</c> is never null where <c>T</c> is a value type.
    /// </summary>
    [Fact]
    public async Task MemberOfDotNetThatMayBeNull_ImplementsOneThatAllowsIt()
    {
        using var library = new SilkLibrary("Lib", "public interface Cored { let Core: Int }; func Main() { }", TestReferences.WithLibrary);
        await AssertRunsAsync(
            """
            import System
            class A : SilentTape(), IUnmarkedPlayer
            class B : Wire(), Cored
            class C : SilentTape(), IQuietPlayer
            class D : WornTape(), IUnmarkedPlayer
            class E : WornTape(), IRetitled
            func Main() {
                let a: Any = A(); let c: Any = C(); let d: Any = D(); (E() as IRetitled).Title = "e"
                Print("${a is IUnmarkedPlayer} ${(B() as Cored).Core} ${c is IQuietPlayer} ${d is IUnmarkedPlayer}")
            }
            """,
            "true 0 true true\n",
            library.Options);
    }

    /// <summary>
    /// A method of a class that does not list the interface must be marked <c>override</c> like one of a class of the library
    /// (rule 4.9).
    /// </summary>
    [Fact]
    public void MethodForAnOverrideThatTheLibraryLeavesOut_MustBeMarkedOverride()
    {
        using var library = new SilkLibrary("Lib", $"{LibraryThatLeavesOut}\nfunc Main() {{ }}");
        AssertDiagnostics(
            library.Options,
            "open class C : Leaves() { open func F(): String = \"f\"; open func G(): Any = 1 }; func Main() { }",
            "SILK2223 1:37: 'F' must be marked 'override' because it implements 'M.F'",
            "SILK2223 1:66: 'G' must be marked 'override' because it implements 'M.G'");
    }

    /// <summary>
    /// A member that is not <c>public</c> wins over a default, but only an explicit implementation makes the class compile
    /// (rule 4.11). An <c>internal</c> one of a library is not there for the class, so the default runs.
    /// </summary>
    [Fact]
    public async Task MemberThatIsNotPublic_NeedsAnExplicitImplementationBesideIt()
    {
        await AssertRunsWithLibraryAsync(
            LibraryWithProtectedMembers,
            """
            class C : B(), A { override func A.F() = super.F() + 10; override let A.P: Int = 30 }
            class D : Leaves(), A { override func F() = 4; override func A.F() = self.F() + 10; override let A.P: Int = 40 }
            func Show(a: A) { Print("${a.F()} ${a.P}") }
            func Main() { Show(C()); Show(D()) }
            """,
            """
            12 30
            14 40

            """);

        using var library = new SilkLibrary("Lib", "public interface A { func F(): Int = 1 }; public open class B { internal func F(): Int = 2 }; func Main() { }");
        await AssertRunsAsync("class C : B(), A; func Main() { Print(C().F()) }", "1\n", library.Options);
    }

    /// <summary>
    /// A class that inherits such a member is reported, also if only the abstract class of the library has the interface.
    /// </summary>
    [Theory]
    [InlineData(
        "class C : B(), A",
        "SILK2340 1:16: 'B.F' cannot implement 'A.F' because it is protected; implement it explicitly, as 'override func A.F'",
        "SILK2340 1:16: 'B.P' cannot implement 'A.P' because it is protected; implement it explicitly, as 'override let A.P'")]
    [InlineData(
        "class C : Leaves()",
        "SILK2340 1:7: 'B.F' cannot implement 'A.F' because it is protected; list 'A' and implement it explicitly, as 'override func A.F'",
        "SILK2340 1:7: 'B.P' cannot implement 'A.P' because it is protected; list 'A' and implement it explicitly, as 'override let A.P'")]
    public void MemberThatIsNotPublicInTheLibrary_IsReported(string program, params string[] errors)
    {
        AssertDiagnostics($"{program}; func Main() {{ }}\n{LibraryWithProtectedMembers}", errors);
        using var library = new SilkLibrary("Lib", $"{LibraryWithProtectedMembers}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", errors);
    }

    /// <summary>
    /// No advice is given to implement an interface that the program cannot use, nor another one whose member .NET cannot
    /// implement apart from that. A <c>protected</c> interface can be used in a subclass.
    /// </summary>
    [Theory]
    [InlineData("class C : OfHidden()", "SILK2198 1:7: 'C' does not implement 'Hidden.F(): Int'")]
    [InlineData("class C : OfBoth()", "SILK2198 1:7: 'C' does not implement 'Hidden.F(): Int' and 'K.F(): Int'")]
    [InlineData(
        "class C : O() { class E : B(), O.Nested }",
        "SILK2340 1:32: 'B.F' cannot implement 'Nested.F' because it is protected; implement it explicitly, as 'override func Nested.F'")]
    [InlineData(
        "class C : OfProperties()",
        "SILK2340 1:7: 'B.P' cannot implement 'Again.P' because it is protected; list 'Again' and implement it explicitly, as 'override var Again.P'")]
    public void InterfaceThatTheProgramCannotUse_IsNotAdvised(string program, params string[] errors)
    {
        using var library = new SilkLibrary("Lib", LibraryWithHiddenInterfaces);
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", errors);
    }

    /// <summary>
    /// What the messages of <see cref="InterfaceThatTheProgramCannotUse_IsNotAdvised"/> advise compiles and runs.
    /// </summary>
    [Fact]
    public async Task AdviceForTheInterfacesOfALibrary_Works()
    {
        using var library = new SilkLibrary("Lib", LibraryWithHiddenInterfaces);
        await AssertRunsAsync(
            """
            class C : O() { class E : B(), O.Nested { override func Nested.F() = 3; func Call(): Int { let n: Nested = self; return n.F() } } }
            class D : OfProperties(), Again { override var Again.P: Int = 4 }
            func Main() {
                let d = D()
                (d as Write).P = 5
                Print("${C.E().Call()} ${(d as Again).P} ${(d as Read).P}")
            }
            """,
            "3 5 5\n",
            library.Options);
    }

    private const string JoinsWithDotNet = """
        public interface B { func Work(hours: Int): String }
        public interface J : IWorker, B { override func Work(hours: Int): String }
        public interface Default : B, IWorker { override func Work(hours: Int): String = "Default" }
        public interface PB { let Target: String }
        public interface PJ : IGreeter, PB { override let Target: String }
        public interface PDefault : PB, IGreeter { override var Target: String get() = "Default" }
        public interface PX : PJ { override var PB.Target: String get() = "X" }
        public interface AB { let Target: Any }
        public interface AJ : IGreeter, AB { override let Target: String }
        public interface AX : AJ { override var AJ.Target: String get() = "X" }
        public interface SJ : IGreeter, PB { override var Target: String }
        public interface SX : SJ { override var SJ.Target: String get() = "X" set(value) { } }
        public interface HB { func Dispose() }
        public interface HJ : IDisposable, HB { override func Dispose() }
        public interface HX : HJ { override func HB.Dispose() { Print("X") } }
        public interface Again : IWorker { override func Work(hours: Int): String }
        public interface VB { let Volume: Int }
        public interface VJ : IVolume, VB { override var Volume: Int }
        public interface VDefault : IVolume, VB { override var Volume: Int get() = 7 set(value) { } }
        """;

    private const string LibraryWithHiddenInterfaces = """
        public interface A { func F(): Int = 1 }
        internal interface Hidden : A { override func F(): Int }
        public interface K : A { override func F(): Int }
        public open class O { protected interface Nested { func F(): Int } }
        public interface Read { let P: Int }
        public interface Again : Read { override let P: Int }
        public interface Write : Read { override var P: Int }
        public open class B { protected open func F(): Int = 2; protected var P: Int = 2 }
        public abstract class OfHidden : B(), Hidden
        public abstract class OfBoth : B(), Hidden, K
        public abstract class OfProperties : B(), Again, Write
        func Main() { }
        """;

    private const string LibraryWithProtectedMembers = """
        public interface A { func F(): Int; let P: Int }
        public open class B { protected open func F(): Int = 2; protected let P: Int = 3 }
        public abstract class Leaves : B(), A
        """;

    private const string LibraryThatLeavesOut = """
        public interface T { func F(): Any; func G(): Any = 5 }
        public interface M : T { override func F(): String; override func G(): String }
        public abstract class Leaves : M
        """;

    /// <summary>
    /// Asserts that <paramref name="program"/> prints <paramref name="expectedOutput"/>, both when it references
    /// <paramref name="library"/>, compiled as an assembly, and in one program with it.
    /// </summary>
    internal static Task AssertRunsWithLibraryAsync(string library, string program, string expectedOutput, CompilationOptions? options = null)
        => AssertRunsWithLibrariesAsync([library], program, expectedOutput, options);

    /// <summary>
    /// Does what <see cref="AssertRunsWithLibraryAsync"/> does with several libraries, each of which references those before it.
    /// </summary>
    internal static async Task AssertRunsWithLibrariesAsync(string[] libraries, string program, string expectedOutput, CompilationOptions? options = null)
    {
        const string Import = "import System\n";
        await AssertRunsAsync($"{Import}{string.Join('\n', libraries)}\n{program}", expectedOutput, options);
        List<SilkLibrary> compiled = [];
        try
        {
            foreach (var (i, library) in libraries.Index())
            {
                compiled.Add(new SilkLibrary($"Lib{i}", $"{Import}{library}\nfunc Main() {{ }}", options));
                options = compiled[^1].Options;
            }

            await AssertRunsAsync(Import + program, expectedOutput, options);
        }
        finally
        {
            compiled.ForEach(static library => library.Dispose());
        }
    }
}
