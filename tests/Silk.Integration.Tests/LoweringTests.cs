using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Syntax;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

/// <summary>
/// The lowerer leaves only the lowered node set in real programs. Programs compiled through
/// <see cref="ProgramRunner"/> are checked there; this class checks the running fixtures,
/// which <see cref="CompilationTests"/> compiles directly.
/// </summary>
public sealed class LoweringTests
{
    private static readonly string FixturesDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures");

    private static readonly string[] RunningFixtureNames = [.. CompilationTests.RunningFixtures.Select(row => (string)row[0])];

    /// <summary>
    /// The fixtures in <see cref="CompilationTests.RunningFixtures"/>, each of which must bind and lower.
    /// </summary>
    public static TheoryData<string> RunningFixtures { get; } = new(RunningFixtureNames);

    [Theory]
    [MemberData(nameof(RunningFixtures))]
    public void RunningFixture_LowersToTheLoweredNodeSetOnly(string fixture)
    {
        var program = Bind(File.ReadAllText(Path.Combine(FixturesDirectory, fixture)));

        Assert.Empty(LoweredTree.HighLevelNodes(Lowerer.Lower(program)).Select(node => node.GetType().Name));
    }

    [Fact]
    public void RunningFixtures_HoldNodesTheLowererRewrites()
    {
        var highLevelNodes = RunningFixtureNames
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

        var program = new Binder().Bind(syntax);
        Assert.False(program.Diagnostics.HasErrors, string.Join(", ", program.Diagnostics));
        return program;
    }
}
