using System.Text.RegularExpressions;
using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The warning about an initializer at the top level that uses a function which reads the property being
/// initialized or a later one (rule 4.22.7): what the program prints, and what it prints once the advice is followed.
/// </summary>
public sealed partial class EarlyReadTests
{
    [Theory]
    [InlineData(
        """
        let Greeting = Build()
        let Total = Compute(5)
        let Name = "Ann"
        let Rate = 3
        func Build(): String = "Hi " + Name
        func Compute(n: Int): Int = n * Rate
        func Main() { Print("[$Greeting] $Total") }
        """,
        "[Hi null] 0\n", 2, "[Hi Ann] 15\n")]
    // Each kind of step, one that uses itself, and a property whose initializer needs another that is too late as well.
    [InlineData(
        """
        let Text: String = Report(2).Line(1)
        let Label: String = Prefix() + "!"
        let Mark = "#"
        open class Base { let Sign: String = Mark }
        class Report(let Width: Int) : Base() {
            var Padding: String = ""
            init { Padding = Fill(Width) }
            func Line(n: Int, end: String = Last): String = "$Sign$Padding$n$end"
        }
        var Last: String
            get() = Label
        func Fill(n: Int): String = n == 0 ? "" : Mark + Fill(n - 1)
        func Prefix(): String = "<$Mark>"
        func Main() { Print("$Text $Label") }
        """,
        "nullnullnull1null <null>!\n", 3, "###1<#>! <#>!\n")]
    // A change that the later initializer undoes.
    [InlineData(
        """
        let First: Int = Next()
        let Second: Int = Next()
        var Count = 10
        func Next(): Int { Count += 1; return Count }
        func Main() { Print("$First $Second $Count") }
        """,
        "1 2 10\n", 2, "11 12 12\n")]
    // Both properties need to move, and the second only can once the first has.
    [InlineData(
        """
        let Sum: Int = Add()
        let Low = 1
        let High: Int = Low + 1
        func Add(): Int = Low + High
        func Main() { Print(Sum) }
        """,
        "0\n", 2, "3\n")]
    public async Task FollowingTheAdvice_EndsTheWarnings(string source, string output, int warnings, string expected)
    {
        await AssertRunsAsync(source, output);
        Assert.Equal(warnings, WarningsOf(source).Length);
        for (var moves = 0; WarningsOf(source) is { Length: > 0 } left; moves++)
        {
            Assert.True(moves < 5, "The advice does not end the warnings.");
            source = Follow(left.First(static warning => warning.Contains("declare", StringComparison.Ordinal)), source);
        }

        await AssertRunsAsync(source, expected);
    }

    /// <summary>
    /// The initializers of another file run before anything there is used, so its properties are never read too early.
    /// </summary>
    [Fact]
    public async Task FunctionsOfAnotherFile_AreNotFollowed()
    {
        using var library = new SilkLibrary("shop", """
            namespace Shop
            public let Shown: String = Text()
            public let Name = "corner"
            public func Text(): String = "at $Name"
            func Main() { }
            """);
        const string Source = """
            let First: String = Shop.Program.Text()
            let Name = "own"
            func Main() { Print("$First $Name ${Shop.Program.Shown}") }
            """;

        Assert.Empty(WarningsOf(Source, library.Options));
        await AssertRunsAsync(Source, "at corner own at null\n", library.Options);
    }

    private static string[] WarningsOf(string source, CompilationOptions? options = null)
    {
        var diagnostics = new Compilation(SourceText.From(source), "program", options ?? CompilationOptions.Default).Compile(new InMemoryAssemblyOutput());
        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.TopLevelPropertyReadBeforeInitialized, diagnostic.Descriptor));
        return [.. diagnostics.Select(static diagnostic => diagnostic.Message)];
    }

    /// <summary>
    /// Moves a declaration of <paramref name="source"/>, which is on one line, to where <paramref name="warning"/> says.
    /// </summary>
    private static string Follow(string warning, string source)
    {
        var names = Advice.Match(warning).Groups;
        var lines = source.Split('\n').ToList();
        var moved = lines.Find(line => IsDeclarationOf(line, names[1].Value))!;
        lines.Remove(moved);
        lines.Insert(lines.FindIndex(line => IsDeclarationOf(line, names[2].Value)), moved);
        return string.Join('\n', lines);

        static bool IsDeclarationOf(string line, string name)
            => line.StartsWith($"let {name}", StringComparison.Ordinal) || line.StartsWith($"var {name}", StringComparison.Ordinal);
    }

    [GeneratedRegex("declare '(.+)' above '(.+)'$")]
    private static partial Regex Advice { get; }
}
