using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Syntax;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

/// <summary>
/// The lowerer leaves only the lowered node set in real programs. Every program the other
/// integration tests compile is also checked, by <see cref="ProgramRunner"/>.
/// </summary>
public sealed class LoweringTests
{
    private static readonly string FixturesDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures");

    [Fact]
    public void EveryFixtureThatBinds_LowersToTheLoweredNodeSetOnly()
    {
        var highLevelNodesBeforeLowering = 0;
        List<string> lowered = [];

        foreach (var file in Directory.GetFiles(FixturesDirectory, "*.silk", SearchOption.AllDirectories))
        {
            var program = BindWithoutErrors(File.ReadAllText(file));
            if (program is null)
                continue;

            highLevelNodesBeforeLowering += LoweredTree.HighLevelNodes(program).Count;
            Assert.Empty(LoweredTree.HighLevelNodes(Lowerer.Lower(program))
                .Select(node => $"{Path.GetRelativePath(FixturesDirectory, file)}: {node.GetType().Name}"));
            lowered.Add(file);
        }

        Assert.Contains(lowered, file => Path.GetFileName(file) == "control-flow.silk");
        Assert.True(highLevelNodesBeforeLowering > 0, "No fixture holds a node the lowerer rewrites.");
    }

    /// <summary>
    /// Parses and binds <paramref name="source"/>, returning <see langword="null"/> if
    /// either reports an error: many fixtures use parts of the language that do not
    /// bind yet.
    /// </summary>
    private static BoundProgram? BindWithoutErrors(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var syntax = parser.Parse();
        if (parser.Diagnostics.HasErrors)
            return null;

        var program = new Binder().Bind(syntax);
        return program.Diagnostics.HasErrors ? null : program;
    }
}
