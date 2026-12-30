using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// What a C# class implements explicitly for its interface keeps running in a subclass with members like it, also
/// if that has a bridge to a default for another member of the interface.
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

    /// <summary>
    /// The explicit implementation is for its own interface only, so a class that lists that again must still choose between the
    /// defaults of others, or between a default and an abstract member.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Hermit(), J0, J1", "1:25")]
    [InlineData("", "class D : Hermit(), IDisposable, IGreeter, J0, J1", "1:48")]
    [InlineData("", "class D : Hermit(), J0, J1, IDisposable, IGreeter", "1:25")]
    [InlineData("", "abstract class D : Hermit(), IDisposable, IGreeter, J0, J1", "1:57")]
    [InlineData("public open class C : Hermit(), IDisposable, IGreeter", "class D : C(), J0, J1", "1:20")]
    [InlineData("public open class C : Hermit(), IDisposable, IGreeter, J0", "class D : C(), J1", "1:16")]
    [InlineData("public open class C : Hermit(), J0", "class D : C(), IDisposable, IGreeter, J1", "1:39")]
    [InlineData("", "class D : Hermit(), IDisposable, IGreeter, J0, A", "1:48", "A")]
    [InlineData("public abstract class C : Hermit(), E", "class D : C(), J0, IDisposable, IGreeter, J1", "1:43")]
    [InlineData("public abstract class C : Hermit(), E, IDisposable, IGreeter", "abstract class D : C(), J0, J1", "1:29")]
    public void DefaultsBesideAnExplicitImplementation_AreAConflict(string classes, string program, string position, string other = "J1")
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            $"{Conflicting}\n{classes}",
            program,
            $"SILK2267 {position}: 'D' inherits 'Dispose' from both 'J0' and '{other}'; override it to choose one",
            $"SILK2267 {position}: 'D' inherits 'Target' from both 'J0' and '{other}'; override it to choose one");

    /// <summary>
    /// The class may have chosen if it has a member with an error.
    /// </summary>
    [Fact]
    public void DefaultsBesideAnExplicitImplementationAndABrokenMember_AreNoConflict()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            Conflicting,
            "class D : Hermit(), IDisposable, IGreeter, J0, J1 { override func Dispose(n: Unknown) { }; override let Target: = 1 }",
            "SILK1003 1:113: Expected type, got '='");

    /// <summary>
    /// The same goes for a member that has a default in the C# interface too.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Grump(), IGreeter, G0, G1", "1:34")]
    [InlineData("public open class C : Grump(), IGreeter, G0", "class D : C(), G1", "1:16")]
    public void DefaultsBesideAnExplicitImplementationOfADefault_AreAConflict(string classes, string program, string position)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            $$"""
            public interface E { let Greeting: String }
            public interface G0 : E { override var Greeting: String get() = "G0" }
            public interface G1 : E { override var Greeting: String get() = "G1" }
            {{classes}}
            """,
            program,
            $"SILK2267 {position}: 'D' inherits 'Greeting' from both 'G0' and 'G1'; override it to choose one");

    /// <summary>
    /// The conflict is also reported if another class has a method that .NET would take for the getter which the C# class
    /// implements. That one is only wrong once the class has chosen.
    /// </summary>
    [Theory]
    [InlineData("J0, J1", "J1")]
    [InlineData("J0, A", "A")]
    public void DefaultsBesideAnAccessorOfTheExplicitImplementation_AreAConflict(string listed, string other)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            """
            public interface E { let Target: Any }
            public interface A { let Target: Any }
            public interface J0 : E { override var Target: Any get() = "J0" }
            public interface J1 : E { override var Target: Any get() = "J1" }
            public open class C : Hermit() { open func get_Target(): String = "C" }
            """,
            $"class D : C(), IGreeter, {listed}",
            $"SILK2267 1:30: 'D' inherits 'Target' from both 'J0' and '{other}'; override it to choose one");

    /// <summary>
    /// The class need not choose between a default and what the C# class implements explicitly, in whatever order it lists the
    /// interfaces. An interface that overrides only the member of the C# interface does not count either.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Hermit(), IGreeter, IDisposable, J0", "J0")]
    [InlineData("", "class D : Hermit(), J0, IGreeter, IDisposable", "J0")]
    [InlineData("", "class D : Hermit(), K, J0", "J0")]
    [InlineData("", "class D : Hermit(), J0, K", "J0")]
    [InlineData("", "class D : Hermit(), IGreeter, IDisposable, J0, J1 { override let E.Target = \"D\"; override func E.Dispose() { Print(\"D\") } }", "D")]
    [InlineData("public open class C : Hermit(), J0", "class D : C(), IGreeter, IDisposable", "J0")]
    [InlineData("public abstract class C : Hermit(), J0", "class D : C(), IGreeter, IDisposable", "J0")]
    [InlineData("public open class C : Hermit(), J0", "class D : C(), K", "J0")]
    [InlineData("public abstract class C : Hermit(), E", "class D : C(), IGreeter, IDisposable, J0", "J0")]
    [InlineData("public abstract class C : Hermit(), E", "class D : C(), J0, K", "J0")]
    [InlineData("public abstract class C : Hermit(), K, E", "class D : C(), J0", "J0")]
    public Task DefaultBesideAnExplicitImplementation_IsNoConflict(string classes, string program, string output) => AssertRunsWithLibraryAsync(
        $$"""
        {{Conflicting}}
        public interface K : IGreeter, IDisposable { override var Target: String get() = "K"; override func Dispose() { Print("K") } }
        {{classes}}
        """,
        $$"""
        {{program}}
        func Main() {
            let d = D()
            Print("${(d as IGreeter).Target} ${(d as E).Target}")
            (d as IDisposable).Dispose()
            (d as E).Dispose()
        }
        """,
        $"hermit {output}\nhermit disposed\n{output}\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The default of <c>J</c> is for the member that the C# class implements, so it is no conflict beside <c>S</c>, whose more
    /// specific type that implementation does not fit. An abstract class leaves the members of <c>S</c> to its subclasses.
    /// </summary>
    [Theory]
    [InlineData("S, J")]
    [InlineData("J, S")]
    public Task DefaultForTheExplicitImplementation_IsNoConflictWithAMoreSpecificOne(string listed) => AssertRunsWithLibraryAsync(
        """
        public interface S : ILoader { override var Origin: String get() = "S"; override func Load(): String = "S" }
        public interface J : ILoader { override var Origin: Any get() = "J"; override func Load(): Any = "J" }
        """,
        $$"""
        abstract class C : ExplicitLoader(), {{listed}}
        class D : C(), J { override let Origin: String = "D"; override func Load(): String = "D" }
        func Main() {
            let d = D()
            Print("${(d as ILoader).Origin} ${(d as S).Origin} ${(d as J).Origin}")
            Print("${(d as ILoader).Load()} ${(d as S).Load()} ${(d as J).Load()}")
        }
        """,
        "D D D\nD D D\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A class that is not abstract must implement the member of <c>S</c>.
    /// </summary>
    [Theory]
    [InlineData("var Origin: {0} get()", "S, J", "Origin: String")]
    [InlineData("var Origin: {0} get()", "J, S", "Origin: String")]
    [InlineData("func Load(): {0}", "S, J", "Load(): String")]
    [InlineData("func Load(): {0}", "J, S", "Load(): String")]
    public void MoreSpecificMemberBesideAnExplicitImplementation_MustBeImplemented(string member, string listed, string missing)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            $$"""
            public interface S : ILoader { override {{member.Replace("{0}", "String", StringComparison.Ordinal)}} = "S" }
            public interface J : ILoader { override {{member.Replace("{0}", "Any", StringComparison.Ordinal)}} = "J" }
            """,
            $"class D : ExplicitLoader(), {listed}",
            $"SILK2198 1:7: 'D' does not implement 'S.{missing}'");

    /// <summary>
    /// An abstract class of a library can list the C# interface again, and leave out a member like that of another interface.
    /// </summary>
    [Fact]
    public Task MemberLeftOutBesideAnExplicitImplementation_IsNoConflict() => AssertRunsWithLibraryAsync(
        """
        public interface E { let Greeting: String }
        public interface A { let Greeting: String }
        public abstract class C : Grump(), A, IGreeter
        """,
        """
        abstract class M : C(), E
        class D : M() { override let Greeting: String = "D" }
        func Main() { let d = D(); Print("${(d as IGreeter).Greeting} ${(d as E).Greeting} ${(d as A).Greeting}") }
        """,
        "D D D\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An explicit implementation that calls a public method through a protected one counts as the public method, unless a
    /// subclass overrides the protected one.
    /// </summary>
    [Theory]
    [InlineData("class C : ChoirSong(), J", "J", "ChoirSong.Sing ChoirSong.Read ChoirSong.Read")]
    [InlineData("class C : LoyalSong(), J", "J", "ChoirSong.Sing ChoirSong.Read ChoirSong.Read")]
    [InlineData("class C : SoloSong() { override func Sing(): String? = null }", "ISong", "SoloSong.SingPart SoloSong.ReadPart SoloSong.ReadPart")]
    public Task PublicMethodBehindAProtectedOne_Runs(string program, string reading, string output) => AssertRunsAsync(
        $$"""
        import System
        interface I { func Read(): Any = "I" }
        interface J : I, ISong { override func Read(): Any }
        {{program}}
        func Main() { let c = C(); Print("${(c as ISong).Sing()} ${(c as ISong).Read()} ${(c as {{reading}}).Read()}") }
        """,
        $"{output}\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An override of the public method must fit the interface if it runs, and only a public method that runs implements an
    /// override of the interface member.
    /// </summary>
    [Theory]
    [InlineData("class C : ChoirSong() { override func Sing(): String? = null }", "SILK2126 4:47: 'Sing' returns 'String?', but 'ISong.Sing' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("class C : LoyalSong() { override func Sing(): String? = null }", "SILK2126 4:47: 'Sing' returns 'String?', but 'ISong.Sing' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("class C : SoloSong(), J", "SILK2198 4:7: 'C' does not implement 'J.Read(): Any'")]
    [InlineData("class C : EndlessSong(), J", "SILK2198 4:7: 'C' does not implement 'J.Read(): Any'")]
    [InlineData("interface K : IFiler { override func File(name: String?, number: Int): String }\nclass C : LoyalFiler(), K", "SILK2198 5:7: 'C' does not implement 'K.File(String?, Int): String'")]
    public void PublicMethodBehindAProtectedOne_MustFit(string program, string error) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $$"""
        import System
        interface I { func Read(): Any = "I" }
        interface J : I, ISong { override func Read(): Any }
        {{program}}
        func Main() { }
        """,
        error);

    /// <summary>The compiler generates <c>ToString</c> for a struct, which does not choose between two inherited ones.</summary>
    [Theory]
    [InlineData("A, B")]
    [InlineData("A, B, ICaption")]
    public void GeneratedMethodOfAStruct_DoesNotSettleAConflict(string listed) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $$"""
        interface A : ICaption { override func ICaption.ToString(): String = "a" }
        interface B : ICaption { override func ICaption.ToString(): String = "b" }
        struct S(let X: Int) : {{listed}}
        func Main() { let c: ICaption = S(1); Print(c.ToString()) }
        """,
        "SILK2267 3:27: 'S' inherits 'ToString' from both 'A' and 'B'; implement it explicitly, as 'override func ICaption.ToString'");

    private const string Conflicting = """
        public interface E { let Target: String; func Dispose() }
        public interface A { let Target: String; func Dispose() }
        public interface J0 : E { override var Target: String get() = "J0"; override func Dispose() { Print("J0") } }
        public interface J1 : E { override var Target: String get() = "J1"; override func Dispose() { Print("J1") } }
        """;

    private static string Lines(string declarations) => declarations.Replace("; ", "\n", StringComparison.Ordinal);
}
