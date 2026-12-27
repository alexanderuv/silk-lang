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
}
