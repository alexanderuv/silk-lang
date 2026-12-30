using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes of a program that extend one of a Silk library which has an interface that the program cannot use, such as an
/// <c>internal</c> one. .NET alone decides what runs for the members of that interface, as for a class of C#.
/// </summary>
public sealed class HiddenInterfaceMemberTests
{
    /// <summary>
    /// With a library, .NET alone decides what runs for the members of the interface, and C# prints the same. In one program,
    /// Silk knows the interface, and what the program means runs.
    /// </summary>
    [Theory]
    // .NET looks for a public member below an abstract class, and only there.
    [InlineData(DefaultOfAHiddenInterface + "public abstract class A : J { func Show() { Print((self as I).F()) } }", "open class C : A() { open func F(): Any = \"C\" }", "default\n", "C\n")]
    [InlineData(DefaultOfAHiddenInterface + "public open class A : J { func Show() { Print((self as I).F()) } }", "open class C : A() { open func F(): Any = \"C\" }", "default\n", "default\n")]
    // Only the hidden interface has the setter that the override adds.
    [InlineData("internal interface I { var P: Int get() = 0 set(v) { Print(\"I\") } }; public interface K { var P: Int get() = 9 }; internal interface J : K, I { override var P: Int get() = 1 set(v) { Print(\"J\") } }; public open class A : J { func Show() { (self as I).P = 7 } }", "class C : A() { override var P: Int get() = 2 set(v) { Print(\"C\") } }", "C\n", "J\n")]
    // The class implements only the public one of two interfaces with the same member.
    [InlineData("internal interface I { func F(): Any }; public interface K { func F(): Any }; internal interface J : I, K { override func F(): Any }; public open class A : J { override func F(): Any = \"A\"; func Show() { Print((self as I).F()) } }", "class C : A(), K { override func K.F(): Any = \"C\" }", "C\n", "A\n")]
    public Task MemberOfAHiddenInterface_RunsWhatDotNetFinds(string library, string program, string whole, string split)
        => new SplitProgram(library, $"{program}; func Main() {{ C().Show() }}").AssertDiffersAsync(whole, split);

    private const string DefaultOfAHiddenInterface = "internal interface I { func F(): Any }; internal interface J : I { override func I.F(): Any = \"default\" }; ";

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
