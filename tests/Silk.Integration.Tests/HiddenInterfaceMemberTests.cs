using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes of a program that extend one of a Silk library which has an interface that the program cannot use, such as an
/// <c>internal</c> one. What runs for the members of that interface is the same as in one program, or the class is an error
/// (rule 4.10.3 and runtime semantics 10.13).
/// </summary>
public sealed class HiddenInterfaceMemberTests
{
    private const string LibraryWithSetter = """
        public interface I { let F: Int }
        internal interface H : I { override var F: Int }
        public abstract class A : H { func T() { (self as H).F = 7 } }
        """;

    /// <summary>
    /// The interface that the program cannot use adds the setter, so only that has it. A class implements it again below one
    /// that does so explicitly.
    /// </summary>
    [Fact]
    public Task SetterOfAHiddenInterface_IsImplementedAgain() => AssertRunsWithLibraryAsync(
        LibraryWithSetter,
        """
        abstract class M : A(), I { override var I.F: Int
            get() = 1
            set(v) { Print("M") } }
        class C : M(), I { override var F: Int
            get() = 2
            set(v) { Print("C") } }
        class D : M()
        open class E : M(), I { override var F: Int = 3 }
        class G : E() { override var F: Int
            get() = 4
            set(v) { Print("G") } }
        class L : K(), I { override var I.F: Int
            get() = 5
            set(v) { Print("L") } }
        abstract class K : M(), I { override var F: Int
            get() = 6
            set(v) { Print("K") } }
        func Main() { C().T(); D().T(); G().T(); L().T() }
        """,
        "C\nM\nG\nL\n");

    /// <summary>
    /// The hidden interface has the setter and a default for it, which no abstract member of the library stands for.
    /// </summary>
    [Fact]
    public Task DefaultSetterOfAHiddenInterface_IsImplementedAgain() => AssertRunsWithLibraryAsync(
        """
        internal interface Sets { var Q: Int get() = 0 set(v) { Print("Sets.Q=$v") } }
        public interface Reads { var Q: Int get() = 9 }
        internal interface Both : Reads, Sets { override var Q: Int get() = 1 set(v) { Print("Both.Q=$v") } }
        public open class A : Both { func T() { (self as Sets).Q = 7; Print((self as Sets).Q) } }
        public abstract class B : Both { func T() { (self as Sets).Q = 7; Print((self as Sets).Q) } }
        """,
        """
        class C : A() { override var Q: Int get() = 2 set(v) { Print("C.Q=$v") } }
        class D : B() { override var Q: Int get() = 3 set(v) { Print("D.Q=$v") } }
        class E : A()
        func Main() { C().T(); D().T(); E().T() }
        """,
        "C.Q=7\n2\nD.Q=7\n3\nBoth.Q=7\n1\n");

    private const string LibraryWithHiddenMember = """
        internal interface P { func Load(): Any; let Origin: Any }
        internal interface P2 : P { override func Load(): String; override let Origin: String }
        public open class D : RemixTape(), P { func Show() { Print("${(self as P).Load()} ${(self as P).Origin}") } }
        public abstract class AbstractD : RemixTape(), P { func Show() { Print("${(self as P).Load()} ${(self as P).Origin}") } }
        public open class Dub : DubbedTape(), P { func Show() { Print("${(self as P).Load()} ${(self as P).Origin}") } }
        public abstract class DubAgain : Dub(), P2
        """;

    /// <summary>
    /// The library implements the hidden interface with a member that a C# class hides. A class overrides the one that hides it, and
    /// that override implements the interface again.
    /// </summary>
    [Fact]
    public Task OverrideOfAMemberThatHidesTheImplementation_Runs() => AssertRunsWithLibraryAsync(
        LibraryWithHiddenMember,
        """
        class A : D() { override func Load(): String = "a"; override let Origin: String = "ao" }
        open class B : AbstractD() { override func Load(): String = "b" }
        class C : B() { override func Load(): String = "c"; override let Origin: String = "co" }
        class None : D()
        class E : DubAgain() { override func Load(): String = "e"; override let Origin: String = "eo" }
        abstract class M : D() { abstract override func Load(): String }
        class F : M() { override func Load(): String = "f" }
        func Main() {
            A().Show(); B().Show(); C().Show(); None().Show(); E().Show(); F().Show()
            let tape: Tape = A()
            Print("${tape.Load()} ${tape.Origin}")
        }
        """,
        """
        a ao
        b Tape.Origin
        c co
        Tape.Load Tape.Origin
        e eo
        f Tape.Origin
        Tape.Load Tape.Origin

        """,
        WithLibrary);

    /// <summary>
    /// The class overrides a property of the library that has no setter in C#, and adds the one that only the hidden interface
    /// has. That interface has a default for it.
    /// </summary>
    [Fact]
    public Task SetterThatAnOverrideAdds_ReplacesTheHiddenDefault() => AssertRunsWithLibraryAsync(
        """
        internal interface I { var Origin: Any }
        internal interface H : I { override var Origin: Any
            get() = "H"
            set(v) { Print("H.set") } }
        public abstract class A : Tape(), I { func Show() { (self as I).Origin = "v"; Print((self as I).Origin) } }
        public abstract class B : A(), H
        """,
        """
        class C : B() { override var Origin: Any
            get() = "C"
            set(v) { Print("C.set") } }
        func Main() { C().Show() }
        """,
        "C.set\nC\n",
        WithLibrary);

    /// <summary>
    /// The class with the override is in a second library, which cannot use the interface either.
    /// </summary>
    [Fact]
    public async Task OverrideInASecondLibrary_RunsAndCanBeOverridden()
    {
        using var first = new SilkLibrary("First", $"{LibraryWithHiddenMember}\nfunc Main() {{ }}", WithLibrary);
        using var second = new SilkLibrary(
            "Second",
            """
            public open class A : D() { override func Load(): String = "a" }
            public abstract class B : AbstractD() { override let Origin: String = "bo" }
            func Main() { }
            """,
            first.Options);
        await AssertRunsAsync(
            """
            class C : A() { override func Load(): String = "c"; override let Origin: String = "co" }
            class E : B() { override func Load(): String = "e"; override let Origin: String = "eo" }
            class G : B()
            func Main() { A().Show(); C().Show(); E().Show(); G().Show() }
            """,
            "a Tape.Origin\nc co\ne eo\nTape.Load bo\n",
            second.Options);
    }

    /// <summary>
    /// A class in a second library implements the member explicitly, and with that also the one of the hidden interface that
    /// .NET cannot implement apart. A class of the program implements both again.
    /// </summary>
    [Theory]
    [InlineData("open", "open", "{ override func F(): Any = \"a\"; override var P: Int = 1;")]
    [InlineData("open", "abstract", "{ override func F(): Any = \"a\"; override var P: Int = 1;")]
    [InlineData("abstract", "open", "{")]
    [InlineData("abstract", "abstract", "{")]
    public Task ExplicitImplementationInASecondLibrary_IsReplaced(string first, string second, string members) => AssertRunsWithLibrariesAsync(
        [
            $$"""
            public interface I { func F(): Any; let P: Int }
            internal interface G { func F(): Any }
            internal interface H : I, G { override func F(): Any; override var P: Int }
            public {{first}} class A : H {{members}}
                func Show() { (self as H).P = 7; Print("${(self as G).F()} ${(self as I).P}") } }
            """,
            $$"""
            public {{second}} class M : A(), I { override func I.F(): Any = "m"; override var I.P: Int
                get() = 2
                set(v) { Print("M.P=$v") } }
            """,
        ],
        """
        class C : M(), I { override func F(): Any = "c"; override var P: Int
            get() = 3
            set(v) { Print("C.P=$v") } }
        class D : M()
        func Main() { C().Show(); D().Show() }
        """,
        "C.P=7\nc 3\nM.P=7\nm 2\n");

    /// <summary>
    /// A nested <c>protected</c> interface is hidden only from some subclasses. One of these keeps the default of an interface
    /// beside a member like it, with a single bridge.
    /// </summary>
    [Theory]
    [InlineData("abstract", "func F(): Any")]
    [InlineData("open", "func F(): Any = \"N\"")]
    public Task DefaultOfANestedProtectedInterface_StaysBesideAMember(string modifier, string member) => AssertRunsWithLibraryAsync(
        $$"""
        public open class O { protected interface N { {{member}} }
            public {{modifier}} class A : N { func Show() { Print((self as N).F()) } } }
        """,
        """
        interface P { func F(): Any }
        open class Q : O() { protected interface J : N { override func N.F(): Any = "J" }
            abstract class E : O.A(), J }
        class Z : Q.E(), P { override func F(): Any = "z" }
        class Y : Z2(), P { override func F(): Any = "y" }
        abstract class Z2 : Q.E()
        func Main() { Z().Show(); Y().Show(); Print((Z() as P).F()) }
        """,
        "J\nJ\nz\n");

    /// <summary>
    /// A member that knows nothing of the hidden interface does not implement it, nor does what overrides that.
    /// </summary>
    [Fact]
    public async Task UnrelatedMember_LeavesTheHiddenDefault()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            internal interface I { func F(): Any = "I" }
            public open class A : I { func Show() { Print((self as I).F()) } }
            func Main() { }
            """);
        await AssertRunsAsync(
            """
            abstract class M : A() { open func F(): Any = "m" }
            open class C : M()
            class D : C() { override func F(): Any = "d" }
            func Main() { C().Show(); D().Show(); Print(D().F()) }
            """,
            "I\nI\nd\n",
            library.Options);
    }

    /// <summary>
    /// .NET would run the member of the class for the hidden interface instead of the default, which the class cannot call. That is
    /// so for an accessor that has the name and signature of a method, too, and the reverse.
    /// </summary>
    [Theory]
    [InlineData("func get_W(): Any", "func I.get_W(): Any = 1", "interface P { let W: Any }", "override let W: Any = 1", "W")]
    [InlineData("let W: Any", "var I.W: Any get() = 1", "interface P { func get_W(): Any }", "override func get_W(): Any = 1", "get_W")]
    [InlineData("func F(): Any", "func I.F(): Any = 1", "interface P { func F(): Any }", "override func F(): Any = 1", "F")]
    public void MemberThatWouldReplaceAHiddenBody_IsReported(string member, string implementation, string other, string own, string name)
    {
        using var library = new SilkLibrary(
            "Lib",
            $$"""
            internal interface I { {{member}} }
            internal interface O : I { override {{implementation}} }
            public abstract class A : O
            func Main() { }
            """);
        var expected = $"Having '{name}' in 'C' beside the one of an interface that it cannot use is not yet supported by the compiler";
        AssertDiagnostics(library.Options, $"class C : A(), P {{ {own} }}\n{other}\nfunc Main() {{ }}", $"SILK2015 1:7: {expected}");
        AssertDiagnostics(library.Options, $"abstract class M : A(); class C : M(), P {{ {own} }}\n{other}\nfunc Main() {{ }}", $"SILK2015 1:31: {expected}");
    }

    /// <summary>
    /// The library runs the body of a hidden interface beside a member like it, and has a bridge for that. A class that lists the
    /// interface of the member again keeps the bridge.
    /// </summary>
    [Fact]
    public Task HiddenBodyBesideAMember_IsKeptWhereTheInterfaceIsListedAgain() => AssertRunsWithLibraryAsync(
        LibraryWithBodyBesideAMember,
        """
        class C : A(), I
        class D : A()
        class E : A(), I { override func F(): Any = "E" }
        func Main() { Print("${(C() as I).F()} ${C().F()} ${(D() as I).F()} ${(E() as I).F()}") }
        """,
        "H A H E\n");

    /// <summary>
    /// The same goes for a property, with a setter or without, and beside a method that is named like its getter.
    /// </summary>
    [Theory]
    [InlineData("let P: Any", "", "open var P: Any = \"A\"", "P")]
    [InlineData("var P: Any", "set(v) { Print(v) }", "open var P: Any = \"A\"", "P")]
    [InlineData("let P: Any", "", "open func get_P(): Any = \"A\"", "get_P()")]
    public Task HiddenPropertyBesideAMember_IsKeptWhereTheInterfaceIsListedAgain(string member, string setter, string own, string use) => AssertRunsWithLibraryAsync(
        $$"""
        public interface I { {{member}} }
        internal interface H : I { override var I.P: Any
            get() = "H"
            {{setter}} }
        public abstract class Z : H
        public abstract class A : Z() { {{own}} }
        """,
        $$"""
        class C : A(), I
        func Main() { Print("${(C() as I).P} ${C().{{use}}}") }
        """,
        "H A\n");

    /// <summary>
    /// The public member is in a class below the one with the bridge. .NET would run it for a class that lists the interface
    /// again, and no bridge of that can call the body.
    /// </summary>
    [Fact]
    public async Task HiddenBodyAboveAnOverride_CannotBeListedAgain()
    {
        using var library = new SilkLibrary("Lib", $"{LibraryWithBodyBesideAMember}\nfunc Main() {{ }}");
        await AssertRunsAsync("class C : B(); func Main() { Print(\"${(C() as I).F()} ${C().F()}\") }", "H B\n", library.Options);
        AssertDiagnostics(
            library.Options,
            "class C : B(), I; func Main() { }",
            "SILK2015 1:7: Having 'F' in 'C' beside the one of an interface that it cannot use is not yet supported by the compiler");
    }

    private const string LibraryWithBodyBesideAMember = """
        public interface I { func F(): Any }
        internal interface H : I { override func I.F(): String = "H" }
        public abstract class Z : H
        public abstract class A : Z() { open func F(): Any = "A" }
        public open class Again : Z() { open func F(): Any = "Again" }
        public open class B : Again() { override func F(): Any = "B" }
        """;
}
