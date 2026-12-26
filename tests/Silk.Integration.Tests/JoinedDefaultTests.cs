using System.Diagnostics;
using System.Globalization;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;

namespace Silk.Integration.Tests;

/// <summary>
/// A default for members that an interface makes one (rule 4.10.6) runs for all of them below a <c>public abstract</c> class
/// that leaves out one and has another default for the other: that class has a bridge to the other default (runtime semantics
/// 10.13). The programs print what they do without <c>public</c>.
/// </summary>
public sealed class JoinedDefaultTests
{
    private const string Leaves = "public abstract class C : Hermit(), E";

    private const string ExplicitDefaults = """
        public interface A { func F(): String; let P: String }
        public interface K : A { override func A.F() = "K"; override var A.P: String get() = "KP" }
        public interface E { func F(): String; let P: String }
        public interface O : K, E { override func F(): String; override let P: String }
        public interface J : O { override func F() = "J"; override var P: String get() = "JP" }
        """;

    private const string ShowsAAndE = """
        func Main() { let d = D(); Print("${(d as A).F()} ${(d as E).F()} ${(d as A).P} ${(d as E).P}") }
        """;

    /// <summary>
    /// A C# base class has one of the interfaces, with a default for the member.
    /// </summary>
    [Theory]
    [InlineData(Leaves, "class D : C(), J")]
    [InlineData(Leaves, "class D : C(), E, IGreeter, J")]
    [InlineData(Leaves, "class D : C(), L")]
    [InlineData(Leaves, "abstract class M : C(), J; class D : M()")]
    [InlineData(Leaves, "abstract class M : C(); class D : M(), J")]
    [InlineData($"{Leaves}; public open class M : C(), J", "class D : M()")]
    [InlineData($"{Leaves}; public open class M : C(), J", "class D : M(), J")]
    [InlineData($"{Leaves}; public abstract class M : C()", "class D : M(), J")]
    [InlineData("public abstract class B : Hermit(); public abstract class C : B(), E", "class D : C(), J")]
    [InlineData("", "class D : Hermit(), J")]
    public Task Default_RunsForTheInterfaceOfTheDotNetClass(string classes, string program) => AssertRunsWithLibraryAsync(
        $$"""
        public interface E { let Greeting: String; func Greet(times: Int): String }
        public interface J : IGreeter, E {
            override var Greeting: String get() = "J"
            override func Greet(times: Int) = "J$times"
        }
        public interface L : J
        {{Lines(classes)}}
        """,
        $$"""
        {{Lines(program)}}
        func Main() {
            let d = D()
            Print("${(d as E).Greeting} ${(d as IGreeter).Greeting} ${(d as J).Greeting}")
            Print("${(d as E).Greet(1)} ${(d as IGreeter).Greet(2)} ${(d as J).Greet(3)}")
        }
        """,
        "J J J\nJ1 J2 J3\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An explicit default is for both members if another interface has made them one, and for its own interface only if not.
    /// </summary>
    [Theory]
    [InlineData("K", "E", "J J J1 J2")]
    [InlineData("K", "IGreeter", "J J J1 J2")]
    [InlineData("IGreeter, E", "E", "J Hello, hermit J1 Hello, hermit!Hello, hermit!")]
    public Task ExplicitDefault_RunsForTheJoinedMembers(string extended, string named, string output) => AssertRunsWithLibraryAsync(
        $$"""
        public interface E { let Greeting: String; func Greet(times: Int): String }
        public interface K : IGreeter, E { override let Greeting: String; override func Greet(times: Int): String }
        public interface J : {{extended}} {
            override var {{named}}.Greeting: String get() = "J"
            override func {{named}}.Greet(times: Int) = "J$times"
        }
        {{Leaves}}
        """,
        """
        class D : C(), J
        func Main() { let d = D(); Print("${(d as E).Greeting} ${(d as IGreeter).Greeting} ${(d as E).Greet(1)} ${(d as IGreeter).Greet(2)}") }
        """,
        $"{output}\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A class below has yet another default for both, or an implementation. A class between has one for the one member only.
    /// </summary>
    [Theory]
    [InlineData("public open class M : C(), J", "class D : M(), N", "N N")]
    [InlineData("public abstract class M : C(), J", "class D : M(), N", "N N")]
    [InlineData("public abstract class M : C(), X", "class D : M(), XJ", "XJ XJ")]
    [InlineData("public open class M : C(), J", "class D : M(), J { override let Greeting = \"D\" }", "D D")]
    [InlineData("public open class M : C(), J", "class D : M(), J { override let E.Greeting = \"D\" }", "D D")]
    public Task LaterDefault_ReplacesTheOneForBoth(string between, string program, string output) => AssertRunsWithLibraryAsync(
        $$"""
        public interface E { let Greeting: String }
        public interface J : IGreeter, E { override var Greeting: String get() = "J" }
        public interface N : J { override var Greeting: String get() = "N" }
        public interface X : IGreeter { override var IGreeter.Greeting: String get() = "X" }
        public interface XJ : X, E { override var Greeting: String get() = "XJ" }
        {{Leaves}}
        {{between}}
        """,
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as E).Greeting} ${(d as IGreeter).Greeting}") }
        """,
        $"{output}\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The same happens without a class of C#, where the other default is an explicit one that the abstract class inherits.
    /// </summary>
    [Theory]
    [InlineData("public abstract class C : K, E", "class D : C(), J")]
    [InlineData("public abstract class C : K, A, E", "class D : C(), J")]
    [InlineData("public abstract class B : K; public abstract class C : B(), E", "class D : C(), J")]
    [InlineData("public abstract class C : K, E; public abstract class M : C(), O", "class D : M(), J")]
    public Task Default_RunsInPlaceOfAnExplicitOne(string classes, string program) => AssertRunsWithLibraryAsync(
        $$"""
        {{ExplicitDefaults}}
        {{Lines(classes)}}
        """,
        $"{program}\n{ShowsAAndE}",
        "J J JP JP\n");

    /// <summary>
    /// The abstract class has only the interface with the member that it leaves out. A class below gets the explicit default, and
    /// already has a bridge to it for another reason if the abstract class is in a library.
    /// </summary>
    [Theory]
    [InlineData("", "abstract class M : C(), K; class D : M(), J")]
    [InlineData("", "public abstract class M : C(), K, E; class D : M(), J")]
    [InlineData("", "abstract class M : C(), K; abstract class N : M(); class D : N(), J")]
    [InlineData("public abstract class M : C(), K", "class D : M(), J")]
    public Task Default_RunsInPlaceOfAnExplicitOneOfAClassBetween(string between, string program) => AssertRunsWithLibraryAsync(
        $$"""
        {{ExplicitDefaults}}
        public abstract class C : E
        {{between}}
        """,
        $"{Lines(program)}\n{ShowsAAndE}",
        "J J JP JP\n");

    /// <summary>
    /// A class of another language extends the abstract class, whose bridge the CLR still keeps.
    /// </summary>
    [Fact]
    public async Task Default_RunsBelowAClassOfAnotherLanguageBetween()
    {
        using var library = new SilkLibrary("Lib", $"{ExplicitDefaults}\npublic abstract class C : K, E\nfunc Main() {{ }}");
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public abstract class B : C()\nfunc Main() { }", library.Options);
        await ProgramRunner.AssertRunsAsync($"class D : B(), J\n{ShowsAAndE}", "J J JP JP\n", between.Options);
    }

    /// <summary>
    /// Several abstract classes leave out members with more specific types or a setter, so that each has an abstract member of
    /// its own. They are in one library or in two.
    /// </summary>
    [Theory]
    [InlineData("public abstract class C : X(), E", "class D : C(), J")]
    [InlineData("public abstract class B : X(), E", "public abstract class C : B(), S", "class D : C(), J")]
    [InlineData("public abstract class B : X(), S", "public abstract class C : B(), E", "class D : C(), J")]
    [InlineData("public abstract class C : X(), E", "abstract class M : C(), S; class D : M(), J")]
    public async Task Default_RunsForMembersWithOtherSignatures(params string[] classes)
    {
        using var dotNet = SilkLibrary.OfAnotherLanguage(
            "DotNet",
            """
            public open class T(let N: String)
            public class U(n: String) : T(n)
            public interface I {
                func F(): T = T("I")
                var P: T get() = T("IP") set(value) { Print("I = ${value.N}") }
            }
            public open class X : I
            func Main() { }
            """);
        const string Interfaces = """
            public interface E { func F(): T; let P: T }
            public interface S { func F(): U; var P: T }
            public interface J : I, E, S {
                override func F() = U("J")
                override var P: T get() = T("JP") set(value) { Print("J = ${value.N}") }
            }

            """;
        var program = $$"""
            {{Lines(classes[^1])}}
            func Main() {
                let d = D()
                Print("${(d as I).F().N} ${(d as E).F().N} ${(d as S).F().N} ${(d as I).P.N} ${(d as E).P.N} ${(d as S).P.N}");
                (d as I).P = T("1");
                (d as S).P = T("2")
            }
            """;
        const string Output = "J J J JP JP JP\nJ = 1\nJ = 2\n";
        await AssertRunsWithLibraryAsync(Interfaces + string.Join('\n', classes[..^1]), program, Output, dotNet.Options);
        await AssertRunsWithLibrariesAsync([Interfaces + classes[0], .. classes[1..^1]], program, Output, dotNet.Options);
    }

    /// <summary>
    /// One interface has a default for the member and another one takes it away, and the member of the base class does not fit. So
    /// the abstract classes leave the member out, also where one lists an interface again, and what a subclass has runs for all.
    /// The base class can be one of another language, and the last abstract class can be in a library of its own.
    /// </summary>
    [Theory]
    [InlineData("open func F(): Any = 0", "public abstract class B : X(), O, D", "A")]
    [InlineData("open func F(): Any = 0", "public abstract class B : X(), O, D", "D")]
    [InlineData("open func F(): Any = 0", "public abstract class B : X(), O, D", "O")]
    [InlineData("open func F(): Any = 0", "public abstract class B0 : X(), O; public abstract class B : B0(), D", "A")]
    [InlineData("abstract func F(): Any", "public abstract class B : X(), O, D", "A")]
    [InlineData("open let F: Any = 0", "public abstract class B : X(), O, D", "A")]
    [InlineData("open let F: Any = 0", "public abstract class B : X(), O, D", "D")]
    [InlineData("abstract let F: Any", "public abstract class B : X(), O, D", "A")]
    public async Task DefaultThatAnotherInterfaceTakesAway_DoesNotRun(string member, string classes, string listed)
    {
        var (declared, @default, use) = member.Contains("func", StringComparison.Ordinal)
            ? ("func F(): String", "func F() = \"D\"", "F()")
            : ("let F: String", "var F: String get() = \"D\"", "F");
        var interfaces = $$"""
            public interface A { {{declared}} }
            public interface O : A { override {{declared}} }
            public interface D : A { override {{@default}} }

            """;
        var baseClass = $"public {(member.StartsWith("abstract", StringComparison.Ordinal) ? "abstract" : "open")} class X {{ {member} }}\n";
        var last = $"public abstract class M : B(), {listed}";
        var program = $$"""
            class C : M() { override {{declared}} = "C" }
            func Main() {
                let c = C()
                Print("${(c as A).{{use}}} ${(c as O).{{use}}} ${(c as D).{{use}}} ${(c as X).{{use}}} ${(c as B).{{use}}}")
            }
            """;
        const string Output = "C C C C C\n";
        await AssertRunsWithLibrariesAsync([$"{interfaces}{baseClass}{Lines(classes)}", last], program, Output);
        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", $"{baseClass}func Main() {{ }}");
        await AssertRunsWithLibraryAsync($"{interfaces}{Lines(classes)}\n{last}", program, Output, dotNet.Options);
    }

    /// <summary>
    /// The default is for two members, and another interface takes it away for one of them. A class implements the two together, so
    /// the abstract classes leave out both. That also goes for the default of a third member that shares one with these.
    /// </summary>
    [Theory]
    [InlineData("func F(): String", "F()", "public interface D : O { override func F() = \"D\" }", "D")]
    [InlineData("func F(): String", "F()", "public interface D : A, E { override func F() = \"D\" }", "D")]
    [InlineData("func F(): String", "F()", "public interface G : E, H { override func F() = \"G\" }; public interface D : A, E, G { override func F() = \"D\" }", "D")]
    [InlineData("func F(): String", "F()", "public interface G : E, H { override func F() = \"G\" }; public interface D : A, E { override func F() = \"D\" }", "G, D")]
    [InlineData("let F: String", "F", "public interface D : O { override var F: String get() = \"D\" }", "D")]
    [InlineData("let F: String", "F", "public interface D : A, E { override var F: String get() = \"D\" }", "D")]
    public async Task DefaultThatAnotherInterfaceTakesAwayForAPart_DoesNotRun(string declared, string use, string defaults, string listed)
    {
        var library = $$"""
            public interface A { {{declared}} }
            public interface E { {{declared}} }
            public interface H { {{declared}} }
            public interface O : A, E { override {{declared}} }
            public interface T : A { override {{declared}} }
            {{Lines(defaults)}}
            public open class X { open {{declared.Replace("String", "Any", StringComparison.Ordinal)}} = 0 }
            public abstract class B : X(), T
            public abstract class M : B(), {{listed}}
            """;
        const string Last = "public abstract class N : M(), E";
        var program = $$"""
            class C : N(), H { override {{declared}} = "C" }
            func Main() {
                let c = C()
                Print("${(c as A).{{use}}} ${(c as E).{{use}}} ${(c as H).{{use}}} ${(c as T).{{use}}} ${(c as D).{{use}}} ${(c as X).{{use}}}")
            }
            """;
        const string Output = "C C C C C C\n";
        await AssertRunsWithLibraryAsync($"{library}\n{Last}", program, Output);
        await AssertRunsWithLibrariesAsync([library, Last], program, Output);
    }

    /// <summary>
    /// A class in C# can implement one of the two members and leave the other to the default. A subclass that does not list the
    /// interfaces keeps both (rule 4.11), although it has a member like them, or leaves one out for another interface.
    /// </summary>
    [Theory]
    [InlineData("func F(): String", "F()", "func F() = \"D\"", "open class C : X() {{ open {0} = \"C\" }}")]
    [InlineData("func F(): String", "F()", "func F() = \"D\"", "public abstract class M : X(), H; class C : M(), H {{ override func H.F() = \"C\" }}")]
    [InlineData("let F: String", "F", "var F: String get() = \"D\"", "open class C : X() {{ open {0} = \"C\" }}")]
    [InlineData("let F: String", "F", "var F: String get() = \"D\"", "public abstract class M : X(), H; class C : M(), H {{ override let H.F = \"C\" }}")]
    public async Task DefaultBelowAClassThatImplementsThePartApart_Runs(string declared, string use, string @default, string classes)
    {
        const string Main = "\nfunc Main() { }";
        using var library = new SilkLibrary("Lib", $$"""
            public interface A { {{declared}} }
            public interface E { {{declared}} }
            public interface D : A, E { override {{@default}} }
            public interface T : A { override {{declared}} }
            """ + Main);
        // The compiler would implement both members together, so it sees only the first one here.
        using var apart = new SilkLibrary("Lib", $$"""
            public interface A { {{declared}} }
            public interface E
            public interface D : A, E
            public interface T : A { override {{declared}} }
            """ + Main);
        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", $$"""public abstract class X : D, T { override {{declared.Replace("F", "A.F", StringComparison.Ordinal)}} = "X" }""" + Main, apart.Options);
        await ProgramRunner.AssertRunsAsync(
            $$"""
            public interface H { {{declared}} }
            {{Lines(string.Format(CultureInfo.InvariantCulture, classes, declared))}}
            func Main() { let c = C(); Print("${(c as A).{{use}}} ${(c as E).{{use}}}") }
            """,
            "X D\n",
            library.Options with { ReferencePaths = [.. library.Options.ReferencePaths, dotNet.Options.ReferencePaths[^1]] });
    }

    /// <summary>
    /// Whether an interface takes a default away is looked up once for all members that belong together, however many there are. So
    /// the program takes about as long as without <c>public</c>, where the classes have no abstract members in .NET.
    /// </summary>
    [Fact]
    public async Task DefaultsOfManyInterfaces_AreFoundInAReasonableTime()
    {
        const int Count = 100;
        var interfaces = Enumerable.Range(2, Count - 1).Select(static i => $$"""public interface P{{i}} : P{{i - 1}} { override let O: String; override func F(): String = "P{{i}}" }""");
        var program = $$"""
            public interface P1 { let O: String; func F(): String }
            {{string.Join('\n', interfaces)}}
            public abstract class K1 : P{{Count}}
            public abstract class K2 : K1(), P{{Count}}
            public abstract class K3 : K2(), P{{Count}}
            class C : K3() { override let O: String = "C" }
            func Main() { let first: P1 = C(); Print("${first.O} ${first.F()}") }
            """;
        var expected = await MeasureAsync(program.Replace("public ", "", StringComparison.Ordinal));
        var actual = await MeasureAsync(program);
        Assert.True(actual < 6 * expected, $"It took {actual}, and {expected} without 'public'.");

        static async Task<TimeSpan> MeasureAsync(string program)
        {
            var time = Stopwatch.StartNew();
            var result = await ProgramRunner.RunAsync(program, inspectAssembly: _ => time.Stop());
            Assert.Equal($"C P{Count}\n", result.Output);
            return time.Elapsed;
        }
    }

    private static string Lines(string declarations) => declarations.Replace("; ", "\n", StringComparison.Ordinal);
}
