using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// What a C# class implements explicitly for its interface keeps running (rule 4.10.3) in a subclass with members like it, also
/// if that has a bridge to a default for another member of the interface (runtime semantics 10.13).
/// </summary>
public sealed class KeptDotNetImplementationTests
{
    /// <summary>
    /// <c>Hermit</c> implements <c>Target</c> explicitly, and leaves <c>Greeting</c> and <c>Greet</c> to the defaults of
    /// <c>IGreeter</c>.
    /// </summary>
    private const string Interfaces = """
        public interface E { let Target: String; let Greeting: String; func Greet(times: Int): String }
        public interface J : E {
            override var Target: String get() = "J"
            override var Greeting: String get() = "JG"
            override func Greet(times: Int) = "J$times"
        }
        public interface G : E {
            override var Greeting: String get() = "GG"
            override func Greet(times: Int) = "G$times"
        }
        """;

    private const string Members = """
        override let Target: String = "D"
            override let Greeting: String = "DG"
            override func Greet(times: Int): String = "D$times"
        """;

    private const string Main = """
        func Main() {
            let d = D()
            Print("${(d as IGreeter).Target} ${(d as IGreeter).Greeting} ${(d as IGreeter).Greet(1)}")
            Print("${(d as E).Target} ${(d as E).Greeting} ${(d as E).Greet(1)}")
        }
        """;

    /// <summary>
    /// The default of another interface, or a public member, is for the members that an abstract class leaves out, but not for
    /// that of the C# interface. It makes no difference whether the abstract class is <c>public</c>.
    /// </summary>
    [Theory]
    [InlineData("public abstract class C : Hermit(), E", "class D : C(), J", "J JG J1")]
    [InlineData("abstract class C : Hermit(), E", "class D : C(), J", "J JG J1")]
    [InlineData("public abstract class B : Hermit(), E; public abstract class C : B()", "class D : C(), J", "J JG J1")]
    [InlineData("public abstract class B : Hermit(); public abstract class C : B(), E", "class D : C(), J", "J JG J1")]
    [InlineData("public abstract class C : Hermit(), E", "abstract class M : C(), J; class D : M()", "J JG J1")]
    [InlineData("public abstract class C : Hermit(), E", $"class D : C() {{ {Members} }}", "D DG D1")]
    [InlineData("abstract class C : Hermit(), E", $"class D : C() {{ {Members} }}", "D DG D1")]
    [InlineData("public abstract class C : Hermit(), G", "class D : C() { override let Target: String = \"D\" }", "D GG G1")]
    [InlineData("public abstract class C : Hermit()", $"class D : C(), E {{ {Members} }}", "D DG D1")]
    [InlineData("abstract class C : Hermit()", $"class D : C(), E {{ {Members} }}", "D DG D1")]
    [InlineData("public abstract class C : Hermit(), E { override let Target: String = \"C\" }", "class D : C(), J", "C JG J1")]
    public Task ExplicitImplementation_IsNotReplaced(string classes, string program, string output)
    {
        var expected = $"hermit Hello, hermit Hello, hermit!\n{output}\n";
        var library = $"{Interfaces}\n{Lines(classes)}";
        // A program cannot use a class of a library that is not 'public'.
        return classes.StartsWith("abstract", StringComparison.Ordinal)
            ? AssertRunsAsync($"import System\n{library}\n{Lines(program)}\n{Main}", expected, TestReferences.WithLibrary)
            : AssertRunsWithLibraryAsync(library, $"{Lines(program)}\n{Main}", expected, TestReferences.WithLibrary);
    }

    /// <summary>
    /// The class can list the C# interface again, and implement only its other members.
    /// </summary>
    [Theory]
    [InlineData("public abstract class C : Hermit(), E", "J, IGreeter", "", "J")]
    [InlineData("public abstract class C : Hermit(), E", "IGreeter, J", "", "J")]
    [InlineData("public abstract class C : Hermit(), E", "IGreeter, E", "override let E.Target: String = \"D\"", "D")]
    [InlineData("public abstract class B : Hermit(), E; public abstract class C : B()", "J, IGreeter", "", "J")]
    public Task ExplicitImplementation_IsNotReplacedInAClassThatListsTheInterface(string classes, string listed, string member, string output) => AssertRunsWithLibraryAsync(
        $"{Interfaces}\n{Lines(classes)}",
        $$"""
        class D : C(), {{listed}} {
            override let Greeting: String = "DG"
            override func Greet(times: Int): String = "D$times"
            {{member}}
        }
        {{Main}}
        """,
        $"hermit DG D1\n{output} DG D1\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The C# class can also implement a member that has a default, as <c>Grump</c> does <c>Greeting</c>. The subclass has no
    /// bridge to that default.
    /// </summary>
    [Theory]
    [InlineData("public abstract class C : Grump(), E", "class D : C(), J", "J")]
    [InlineData("public abstract class C : Grump(), E", "class D : C(), J, IGreeter", "J")]
    [InlineData("public abstract class C : Grump(), E", "class D : C(), IGreeter, J", "J")]
    [InlineData("public abstract class C : Grump(), E", "abstract class M : C(), J, IGreeter; class D : M()", "J")]
    [InlineData("public abstract class C : Grump(), E", "class D : C(), E, IGreeter { override let E.Greeting: String = \"D\" }", "D")]
    [InlineData("public abstract class B : Grump(), E; public abstract class C : B()", "class D : C(), J, IGreeter", "J")]
    public Task ExplicitImplementationOfADefault_IsNotReplaced(string classes, string program, string output) => AssertRunsWithLibraryAsync(
        $$"""
        public interface E { let Greeting: String }
        public interface J : E { override var Greeting: String get() = "J" }
        {{Lines(classes)}}
        """,
        $$"""
        {{Lines(program)}}
        func Main() { let d = D(); Print("${(d as IGreeter).Greeting} ${(d as E).Greeting}") }
        """,
        $"Grr {output}\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The same goes below a class of another language between the two of Silk.
    /// </summary>
    [Theory]
    [InlineData("class D : M(), J", "J JG J1")]
    [InlineData($"class D : M(), E {{ {Members} }}", "D DG D1")]
    public async Task ExplicitImplementation_IsNotReplacedBelowAClassOfAnotherLanguage(string program, string output)
    {
        using var library = new SilkLibrary(
            "Lib", $"import System\n{Interfaces}\npublic abstract class C : Hermit(), E\nfunc Main() {{ }}", TestReferences.WithLibrary);
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public abstract class M : C()\nfunc Main() { }", library.Options);
        await AssertRunsAsync($"import System\n{program}\n{Main}", $"hermit Hello, hermit Hello, hermit!\n{output}\n", between.Options);
    }

    private static string Lines(string declarations) => declarations.Replace("; ", "\n", StringComparison.Ordinal);
}
