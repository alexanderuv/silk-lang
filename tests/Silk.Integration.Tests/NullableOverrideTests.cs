using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Overrides and implementations whose type is a subtype of a nullable type (rule 4.9.1). Each program also runs with its first
/// types in a library that is compiled apart.
/// </summary>
public sealed class NullableOverrideTests
{
    private static async Task AssertRunsInOneAndApartAsync(string declarations, string program, string output)
    {
        await AssertRunsAsync($"{declarations}\n{program}", output);
        await AssertRunsWithLibraryAsync($"{declarations}", program, output);
    }

    /// <summary>
    /// A call through each class and interface runs the last override, also where .NET needs another return type for it.
    /// </summary>
    [Fact]
    public Task Override_CanPromiseMoreThanANullableType() => AssertRunsInOneAndApartAsync("""
        public interface Shape
        public interface Named
        public open class Both : Shape, Named
        public open class A {
            public open func F(): Shape? = null
            public open func G(): String? = null
            public open let P: Any? = null
        }
        public interface I { func F(): Shape?; func G(): String?; let P: Any? }
        """, """
        open class B : A(), I {
            override func F(): Both? = Both()
            override func G(): String = "g"
            override let P: String? = null
        }
        class C : B() {
            override func F(): Both = Both()
            override func G() = "gg"
            override let P = "p"
        }
        class D : A(), I
        func Show(a: A, i: I) { Print("${a.F()} ${i.F()} ${a.G()} ${i.G()} ${a.P} ${i.P}") }
        func Main() {
            Show(B(), B())
            Show(C(), C())
            Show(D(), D())
            let b: B = C()
            Print("${b.G().Length} ${b.P?.Length} ${C().P.Length}")
        }
        """, """
        Both Both g g null null
        Both Both gg gg p p
        null null null null null null
        2 1 1

        """);

    /// <summary>
    /// The same in a struct, for an explicit implementation, and for the default of an interface that overrides another.
    /// </summary>
    [Fact]
    public Task Implementation_CanPromiseMoreThanANullableType() => AssertRunsInOneAndApartAsync("""
        public interface I { func F(): Any? = null; let P: String? }
        public interface Loud : I { override func F(): String = "loud" }
        public interface Quiet : I { override func I.F(): String = "quiet" }
        """, """
        struct S(override let P: String) : I { override func F(): String = "s" }
        class C : I { override func I.F(): String = "c"; override let I.P: String = "cp" }
        class D : Loud { override let P: String? = null }
        class E : Quiet { override let P: String = "ep" }
        class G : Loud { override func F(): String = "g${super.F()}"; override let P: String = "gp" }
        func Show(i: I) { Print("${i.F()} ${i.P}") }
        func Main() {
            Show(S("sp"))
            Show(C())
            Show(D())
            Show(E())
            Show(G())
            Print("${S("sp").P.Length} ${D().F().Length} ${(G() as Loud).F().Length}")
        }
        """, """
        s sp
        c cp
        loud null
        quiet ep
        gloud gp
        2 4 5

        """);

    /// <summary>
    /// One member is both inherited ones if it promises what each does, and a use through an interface that has both means the
    /// one that promises the most.
    /// </summary>
    [Fact]
    public Task OneMember_CanImplementTwoThatDifferInNull() => AssertRunsInOneAndApartAsync("""
        public interface I { func F(): Any?; let P: String? }
        public interface J { func F(): String; let P: String }
        public interface K : I, J
        public open class Base { public open func F(): String = "base"; public let P: String = "bp" }
        """, """
        class A : Base(), I, J
        class B : K { override func F(): String = "b"; override let P: String = "p" }
        struct S(override let P: String) : I, J { override func F() = "s" }
        func Show(i: I, j: J) { Print("${i.F()} ${i.P} ${j.F().Length} ${j.P.Length}") }
        func ShowBoth(k: K) { Print("${k.F().Length} ${k.P.Length}") }
        func Main() {
            Show(A(), A())
            Show(B(), B())
            Show(S("sp"), S("sp"))
            ShowBoth(B())
        }
        """, """
        base bp 4 2
        b p 1 1
        s sp 1 2
        1 1

        """);

    /// <summary>
    /// The type of neither inherited member fits both, but a third one does, with and without null.
    /// </summary>
    [Fact]
    public async Task OneMember_CanImplementTwoOfUnrelatedTypes()
    {
        await AssertRunsInOneAndApartAsync("""
            public interface I { func F(): Any }
            public interface J { func F(): String? }
            """, """
            class D : I, J { override func F(): String = "d" }
            func Main() { Print("${(D() as I).F()} ${(D() as J).F()}") }
            """, "d d\n");
        await AssertRunsInOneAndApartAsync("""
            public interface Shape
            public interface Named
            public class Both : Shape, Named
            public interface I { func F(): Shape? }
            public interface J { func F(): Named? }
            public abstract class Base : I, J
            public interface K : I, J { override func F(): Both? }
            """, """
            class A : I, J { override func F(): Both? = Both() }
            struct S : I, J { override func F(): Both? = null }
            class B : Base() { override func F(): Both? = Both() }
            class C : K { override func F(): Both = Both() }
            func Show(i: I, j: J) { Print("${i.F()} ${j.F()}") }
            func Main() {
                Show(A(), A())
                Show(S(), S())
                Show(B(), B())
                Show(C(), C())
            }
            """, """
            Both Both
            null null
            Both Both
            Both Both

            """);
    }

    [Fact]
    public Task DotNetMember_CanBeOverriddenWithoutNull() => AssertRunsAsync("""
        class Line : System.IO.StringReader("a") { override func ReadLine(): String = "line" }
        class Text(let X: Int) {
            override func ToString(): String = "$X"
            override func Equals(other: Any?): Bool = other is Text && other.X == X
            override func GetHashCode(): Int = X
        }
        func Main() {
            let reader: System.IO.TextReader = Line()
            Print("${reader.ReadLine()} ${Line().ReadLine().Length}")
            Print("${Text(1)} ${Text(1) == Text(1)} ${Text(1).Equals(null)}")
        }
        """, """
        line 4
        1 true false

        """, WithLibrary);

    /// <summary>
    /// An abstract class of a library leaves a member that is never null to its subclasses, beside a C# one that may be null and that
    /// it can or cannot override.
    /// </summary>
    [Fact]
    public Task MemberThatAnAbstractClassLeavesOut_IsImplementedInAnotherAssembly() => AssertRunsWithLibraryAsync(
        """
        public interface StrictTrack : IUnmarkedPlayer { override let Track: String }
        public interface StrictPlay : IUnmarkedPlayer { override func Play(): String }
        public abstract class Track : LostTrackPlayer(), StrictTrack
        public abstract class Play : WornTape(), StrictPlay
        """,
        """
        class A : Track() { override let Track: String = "A" }
        class B : Track(), StrictTrack { override let StrictTrack.Track: String = "B" }
        class C : Play(), StrictPlay { override func StrictPlay.Play(): String = "C" }
        func Main() {
            Print("${(A() as IUnmarkedPlayer).Track}, ${A().Track}")
            Print("${(B() as IUnmarkedPlayer).Track}, ${B().Track}")
            Print("${(C() as IUnmarkedPlayer).Play()}, ${C().Play()}")
        }
        """,
        "A, A\nB, null\nC, null\n",
        WithLibrary);

    /// <summary>
    /// A member that fits an interface member only because it is never null implements it again where an explicit implementation
    /// is inherited, if its type lists the interface (rule 4.10.6). A method that takes no null is another one.
    /// </summary>
    [Fact]
    public Task Member_ReplacesAnInheritedExplicitOneOfANullableType() => AssertRunsInOneAndApartAsync("""
        public interface I { func F(): String?; let P: String?; func G(s: String?): String }
        public open class U : I {
            override func I.F(): String? = null
            override let I.P: String? = null
            override func I.G(s: String?): String = s ?? "null"
        }
        public interface J : I {
            override func I.F(): String? = null
            override var I.P: String?
                get() = null
            override func I.G(s: String?): String = s ?? "null"
        }
        """, """
        open class B : U() {
            open func F(): String = "b"
            open let P: String = "bp"
            open func G(s: String): String = "b$s"
        }
        class D : B(), I {
            override func F(): String = "d"
            override let P: String = "dp"
            override func G(s: String): String = "d$s"
        }
        class NotListed : B() { override func F(): String = "n"; override let P: String = "np" }
        class E : U(), I { override func F() = "e"; override let P = "ep" }
        abstract class Between : U(), I { abstract override func F(): String; abstract override let P: String }
        class A : Between() { override func F(): String = "a"; override let P: String = "ap" }
        struct S(override let P: String) : J { override func F(): String = "s"; func G(s: String): String = "s$s" }
        func Show(i: I) { Print("${i.F() ?? "null"} ${i.P ?? "null"} ${i.G(null)}") }
        func Main() {
            Show(D())
            Show(NotListed())
            Show(E())
            Show(A())
            Show(S("sp"))
            Print("${D().G("1")} ${S("").G("2")}")
        }
        """, """
        d dp null
        null null null
        e ep null
        a ap null
        s sp null
        d1 s2

        """);

    /// <summary>
    /// A <c>var</c> has exactly the type of what it implements (rule 4.9.1), so a <c>String</c> one is unrelated to a
    /// <c>String?</c> that is implemented explicitly, also if that is only read, and needs no <c>override</c> for it.
    /// </summary>
    [Fact]
    public Task PropertyWithASetter_IsApartFromAnExplicitOneOfANullableType() => AssertRunsInOneAndApartAsync("""
        public interface I { let P: String? }
        public open class U : I { override let I.P: String? = "u" }
        public interface J : I {
            override var I.P: String?
                get() = "j"
        }
        """, """
        open class B : U() { open var P: String = "b" }
        class D : B(), I { override var P: String = "d" }
        class E : U(), I { var P = "e" }
        abstract class Between : U(), I { abstract var P: String }
        class A : Between() { override var P: String = "a" }
        class Same : U(), I { override var P: String? = "same" }
        class C : J { var P: String = "c" }
        struct S(var P: String) : J
        func Show(i: I, own: String?) { Print("${i.P} $own") }
        func Main() {
            let d = D()
            d.P += "!"
            Show(d, d.P)
            Show(E(), E().P)
            Show(A(), A().P)
            Show(Same(), Same().P)
            Show(C(), C().P)
            Show(S("s"), S("s").P)
        }
        """, """
        u d!
        u e
        u a
        same same
        j c
        j s

        """);

    [Fact]
    public Task Member_ReplacesOrIsApartFromAnInheritedExplicitOneOfACSharpInterface() => AssertRunsWithLibraryAsync("""
        public open class U : IQuietRadio {
            override func IQuietRadio.Play(): String? = null
            override let IQuietRadio.Track: String? = null
        }
        """, """
        open class B : U() { open func Play(): String = "b"; open let Track: String = "bt" }
        class D : B(), IQuietRadio { override func Play(): String = "d"; override let Track: String = "dt" }
        class E : U(), IQuietRadio { override func Play(): String = "e"; var Track: String = "et" }
        func Show(radio: IQuietRadio) { Print("${radio.Play() ?? "null"} ${radio.Track ?? "null"}") }
        func Main() {
            Show(D())
            Show(E())
            Print(E().Track)
        }
        """, """
        d dt
        e null
        et

        """, WithLibrary);

    /// <summary>
    /// What a C# class runs for its interface comes before an explicit default, so an override of that needs the type of the
    /// interface member if it has a setter, unless a class of Silk between them implements the member explicitly.
    /// </summary>
    [Fact]
    public async Task PropertyWithASetter_IsNotApartFromWhatACSharpClassImplements()
    {
        const string Loud = """
            interface Loud : IQuietRadio {
                override var IQuietRadio.Track: String?
                    get() = "loud"
            }
            """;
        foreach (var header in (string[])["OpenQuietSound(), Loud", "OpenQuietSound(), IQuietRadio", "Between(), Loud"])
        {
            AssertDiagnostics(
                WithLibrary,
                $$"""
                import System
                class C : {{header}} { override var Track: String = "c" }
                {{Loud}}
                open class Between : OpenQuietSound() { override var Track: String = "between" }
                func Main() { }
                """,
                $"SILK2210 2:{header.Length + 34}: Property 'Track' must have type 'String?' like 'IQuietRadio.Track', because it has a setter");
        }

        await AssertRunsAsync($$"""
            import System
            {{Loud}}
            class A : OpenQuietSound(), Loud
            open class Between : OpenQuietSound(), IQuietRadio { override let IQuietRadio.Track: String? = "between" }
            class C : Between(), Loud { override var Track: String = "c" }
            func Main() {
                Print((A() as IQuietRadio).Track ?? "null")
                Print("${(C() as IQuietRadio).Track} ${C().Track}")
            }
            """, "OpenQuietSound.Track\nbetween c\n", WithLibrary);
    }

    /// <summary>
    /// Without <c>override</c>, a member that would implement the interface member again is an error, as for types without null.
    /// </summary>
    [Theory]
    [InlineData("class E : U(), I { func F(): String = \"e\" }", "SILK2223 1:25: 'F' must be marked 'override' because it implements 'I.F'")]
    [InlineData("class E : U(), I { let P: String = \"e\" }", "SILK2223 1:24: 'P' must be marked 'override' because it implements 'I.P'")]
    [InlineData("class E : U(), I { var P: String? = null }", "SILK2223 1:24: 'P' must be marked 'override' because it implements 'I.P'")]
    [InlineData("struct E : J { func F(): String = \"e\" }", "SILK2223 1:21: 'F' must be marked 'override' because it implements 'I.F'")]
    [InlineData(
        "class E : U(), I { override var P: String = \"e\" }",
        "SILK2210 1:36: Property 'P' must have type 'String?' like 'I.P', because it has a setter")]
    public void Member_ThatWouldReplaceAnExplicitOne_NeedsOverrideAndItsType(string program, string expected)
    {
        const string Library = """
            public interface I { func F(): String?; let P: String? }
            public open class U : I { override func I.F(): String? = null; override let I.P: String? = null }
            public interface J : I { override func I.F(): String? = null; override var P: String? get() = null }
            func Main() { }
            """;
        AssertDiagnostics($"{program}\n{Library}", expected);
        using var library = new SilkLibrary("Lib", Library);
        AssertDiagnostics(library.Options, $"{program}\nfunc Main() {{ }}", expected);
    }
}
