using System.Collections.Frozen;
using System.Reflection;
using Silk.Compiler;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;

namespace Silk.Testing;

/// <summary>
/// Checks that a program holds only the lowered node set the emitter handles: the
/// node types <see cref="LoweredTreeVisitor"/> has a method for.
/// </summary>
internal static class LoweredTree
{
    /// <summary>
    /// The node types <see cref="LoweredTreeVisitor"/> has a method for: the
    /// lowered node set, the only types that may remain after lowering (though not
    /// every node of them may; see <see cref="HighLevelNodes(BoundProgram)"/>).
    /// </summary>
    public static readonly IReadOnlySet<Type> LoweredNodeTypes = typeof(LoweredTreeVisitor)
        .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(method => method.IsAbstract)
        .Select(method => method.GetParameters().Single().ParameterType)
        .ToFrozenSet();

    /// <summary>
    /// Every node of <paramref name="program"/>'s function and constructor bodies, of the initializers
    /// of its types and top-level properties, and of the parameter defaults that the lowerer rewrites.
    /// </summary>
    /// <remarks>
    /// Some nodes of lowered types also count: a call whose arguments are out of parameter
    /// order, which the lowerer rewrites into one that passes them in parameter order; a call
    /// whose receiver it stores in a local;
    /// a <c>String + value</c>, which it rewrites into a concatenation; and a call of an
    /// intrinsic, which it replaces.
    /// </remarks>
    public static IReadOnlyList<BoundNode> HighLevelNodes(BoundProgram program)
        => HighLevelNodes(program.Types, program.Properties, program.Functions);

    /// <inheritdoc cref="HighLevelNodes(BoundProgram)"/>
    public static IReadOnlyList<BoundNode> HighLevelNodes(LoweredProgram program)
        => HighLevelNodes(program.Types, program.Properties, program.Functions);

    private static List<BoundNode> HighLevelNodes(IEnumerable<BoundDeclaredType> types, BoundTopLevelProperties properties, IEnumerable<BoundFunction> functions)
        => Nodes(types, properties, functions).Where(IsHighLevel).ToList();

    private static bool IsHighLevel(BoundNode node)
        => !LoweredNodeTypes.Contains(node.GetType())
            || node is BoundCallExpression { IsInParameterOrder: false } or BoundCallExpression { NeedsReceiverCopy: true }
            || node is BoundBinaryExpression { Operator.Kind: BoundBinaryOperatorKind.StringConcatenation }
            || node is BoundCallExpression { Function.CallKind: CallKind.Intrinsic };

    /// <summary>
    /// Every node of <paramref name="program"/>'s function and constructor bodies, of the initializers
    /// of its types and top-level properties, and of the parameter defaults, in the order a walker visits them.
    /// </summary>
    public static IReadOnlyList<BoundNode> Nodes(LoweredProgram program) => Nodes(program.Types, program.Properties, program.Functions);

    private static List<BoundNode> Nodes(IEnumerable<BoundDeclaredType> types, BoundTopLevelProperties properties, IEnumerable<BoundFunction> functions)
    {
        var walker = new Collector();
        foreach (var type in types)
        {
            foreach (var constructor in type.Constructors)
            {
                if (constructor.BaseCall is { } baseCall)
                    walker.Visit(baseCall);
                VisitCallable(constructor, constructor.Body);
            }

            walker.Visit(type.Initializers);
        }

        walker.Visit(properties.Initializers);
        foreach (var function in functions)
            VisitCallable(function, function.Body);

        return walker.Nodes;

        void VisitCallable(BoundCallable callable, BoundBlockStatement? body)
        {
            foreach (var value in callable.Defaults)
            {
                if (value is not null)
                    walker.Visit(value);
            }

            if (body is not null)
                walker.Visit(body);
        }
    }

    /// <summary>
    /// Asserts that <paramref name="program"/> holds no node the lowerer rewrites.
    /// </summary>
    public static void AssertLowered(LoweredProgram program)
        => Assert.Empty(Nesting.RunWithEnoughStack(() => HighLevelNodes(program)).Select(node => node.GetType().Name));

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
