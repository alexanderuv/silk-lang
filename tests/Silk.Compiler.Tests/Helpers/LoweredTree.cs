using System.Collections.Frozen;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Checks that a program holds only the lowered node set the emitter handles: the
/// node types <see cref="LoweredTreeVisitor{TResult}"/> has a method for.
/// </summary>
/// <remarks>
/// Shared with the integration tests, which link this file.
/// </remarks>
internal static class LoweredTree
{
    /// <summary>
    /// The node types <see cref="LoweredTreeVisitor{TResult}"/> has a method for: the
    /// lowered node set, the only types that may remain after lowering (though not
    /// every node of them may; see <see cref="HighLevelNodes(BoundProgram)"/>).
    /// </summary>
    public static readonly IReadOnlySet<Type> LoweredNodeTypes = typeof(LoweredTreeVisitor<object>)
        .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(method => method.IsAbstract)
        .Select(method => method.GetParameters().Single().ParameterType)
        .ToFrozenSet();

    /// <summary>
    /// Every node of <paramref name="program"/>'s function bodies and parameter defaults
    /// that the lowerer rewrites.
    /// </summary>
    /// <remarks>
    /// Some nodes of lowered types also count: a call whose arguments are out of parameter
    /// order, which the lowerer rewrites into one that passes them in parameter order;
    /// a <c>String + value</c>, which it rewrites into a concatenation; and a
    /// <c>Print</c> of a value that is neither a <c>String</c> nor an error, whose
    /// argument it converts to text.
    /// </remarks>
    public static IReadOnlyList<BoundNode> HighLevelNodes(BoundProgram program)
        => HighLevelNodes(program.Functions);

    /// <inheritdoc cref="HighLevelNodes(BoundProgram)"/>
    public static IReadOnlyList<BoundNode> HighLevelNodes(LoweredProgram program)
        => HighLevelNodes(program.Functions);

    private static List<BoundNode> HighLevelNodes(IEnumerable<BoundFunction> functions)
        => Nodes(functions).Where(IsHighLevel).ToList();

    private static bool IsHighLevel(BoundNode node)
        => !LoweredNodeTypes.Contains(node.GetType())
            || node is BoundCallExpression { IsInParameterOrder: false }
            || node is BoundBinaryExpression { Operator.Kind: BoundBinaryOperatorKind.StringConcatenation }
            || (node is BoundCallExpression { Arguments: [var argument] } call
                && call.Function == BuiltInFunctions.Print && argument.Type != TypeSymbol.String && argument.Type != TypeSymbol.Error);

    /// <summary>
    /// Every node of <paramref name="program"/>'s function bodies and parameter defaults, in
    /// the order a walker visits them.
    /// </summary>
    public static IReadOnlyList<BoundNode> Nodes(LoweredProgram program) => Nodes(program.Functions);

    private static List<BoundNode> Nodes(IEnumerable<BoundFunction> functions)
    {
        var walker = new Collector();
        foreach (var function in functions)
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
    public static void AssertLowered(LoweredProgram program)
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
