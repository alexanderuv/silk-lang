using Silk.Compiler.Binding;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Integration.Tests;

/// <summary>
/// The harness checks that every program it compiles, the running fixtures among them, reaches
/// the emitter holding only the lowered node set. This class checks that the fixtures give that
/// check something to catch.
/// </summary>
public sealed class LoweringTests
{
    private static readonly string FixturesDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures");

    [Fact]
    public void RunningFixtures_HoldNodesTheLowererRewrites()
    {
        var highLevelNodes = CompilationTests.RunningFixtures.Select(row => (string)row[0])
            .Sum(fixture => LoweredTree.HighLevelNodes(Bind(File.ReadAllText(Path.Combine(FixturesDirectory, fixture)))).Count);

        Assert.True(highLevelNodes > 0, "No fixture holds a node the lowerer rewrites.");
    }

    /// <summary>
    /// Parses and binds <paramref name="source"/>, asserting neither reports an error.
    /// </summary>
    private static BoundProgram Bind(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var syntax = parser.Parse();
        Assert.False(parser.Diagnostics.HasErrors, string.Join(", ", parser.Diagnostics));

        var program = new Binder(TestReferences.Core).Bind(syntax);
        Assert.False(program.Diagnostics.HasErrors, string.Join(", ", program.Diagnostics));
        return program;
    }
}
