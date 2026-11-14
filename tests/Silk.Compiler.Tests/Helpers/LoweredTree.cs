using System.Collections.Frozen;
using Silk.Compiler.Binding;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Checks that a bound program holds only the basic nodes the emitter handles.
/// </summary>
/// <remarks>
/// Shared with the integration tests, which link this file.
/// </remarks>
internal static class LoweredTree
{
    /// <summary>
    /// The node types the lowerer rewrites, which must not remain after lowering.
    /// </summary>
    public static readonly FrozenSet<Type> HighLevelNodeTypes = FrozenSet.Create(
    [
        typeof(BoundWhenExpression),
        typeof(BoundWhenEntry),
        typeof(BoundForRangeStatement),
        typeof(BoundRangeTestExpression),
        typeof(BoundStringTemplateExpression),
    ]);

    /// <summary>
    /// Every node of <paramref name="program"/>'s function bodies and parameter defaults
    /// that the lowerer rewrites.
    /// </summary>
    /// <remarks>
    /// A call whose arguments are out of parameter order also counts: the lowerer
    /// rewrites it into one that passes them in parameter order.
    /// </remarks>
    public static IReadOnlyList<BoundNode> HighLevelNodes(BoundProgram program)
        => Nodes(program).Where(IsHighLevel).ToList();

    private static bool IsHighLevel(BoundNode node)
        => HighLevelNodeTypes.Contains(node.GetType()) || node is BoundCallExpression { IsInParameterOrder: false };

    /// <summary>
    /// Every node of <paramref name="program"/>'s function bodies and parameter defaults, in
    /// the order a walker visits them.
    /// </summary>
    public static IReadOnlyList<BoundNode> Nodes(BoundProgram program)
    {
        var walker = new Collector();
        foreach (var function in program.Functions)
        {
            foreach (var value in function.Defaults)
            {
                if (value is not null)
                    walker.Visit(value);
            }

            walker.Visit(function.Body);
        }

        return walker.Nodes;
    }

    /// <summary>
    /// Asserts that <paramref name="program"/> holds no node the lowerer rewrites.
    /// </summary>
    public static void AssertLowered(BoundProgram program)
        => Assert.Empty(HighLevelNodes(program).Select(node => node.GetType().Name));

    private sealed class Collector : BoundTreeWalker
    {
        public List<BoundNode> Nodes { get; } = [];

        protected internal override object? Visit(BoundNode node)
        {
            Nodes.Add(node);
            return base.Visit(node);
        }
    }
}
