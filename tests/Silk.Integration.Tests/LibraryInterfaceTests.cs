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
            """;
        AssertDiagnostics($"{program}; func Main() {{ }}\n{Library}", expected);
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"{program}; func Main() {{ }}", expected);
    }

    /// <summary>
    /// Compiles <paramref name="library"/> as an assembly and asserts that <paramref name="program"/>, which references it,
    /// prints <paramref name="expectedOutput"/>, and that both do in one program.
    /// </summary>
    private static async Task AssertRunsWithLibraryAsync(string library, string program, string expectedOutput, CompilationOptions? options = null)
    {
        const string Import = "import System\n";
        await AssertRunsAsync($"{Import}{library}\n{program}", expectedOutput, options);
        using var compiled = new SilkLibrary("Lib", $"{Import}{library}\nfunc Main() {{ }}", options);
        await AssertRunsAsync(Import + program, expectedOutput, compiled.Options);
    }
}
