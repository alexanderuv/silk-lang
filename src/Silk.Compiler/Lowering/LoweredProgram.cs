using System.Collections.Frozen;
using Silk.Compiler.Binding;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lowering;

/// <summary>
/// A program the <see cref="Lowerer"/> rewrote into the lowered node set, which is
/// what flow analysis and the emitter take. Only a program without errors is emitted.
/// </summary>
/// <remarks>
/// Only <see cref="Lowerer.Lower"/>, <see cref="FirstAssignmentRewriter.Rewrite"/> and the passes that use <see cref="RewriteWith"/>
/// build one outside tests. The type does not check its nodes: a node of a kind the lowerer
/// rewrites fails when a <see cref="LoweredTreeVisitor"/> visits it.
/// </remarks>
/// <param name="types">Each type that the program declares, with the code that creates its objects lowered, in source order.</param>
/// <param name="properties">The properties at the top level, with their initializers lowered.</param>
/// <param name="functions">Every function and generated method, with its body and defaults lowered.</param>
/// <param name="mainFunction">The lowered Main function, if the program has one.</param>
/// <param name="namespace">The namespace of the program, or an empty string for the root one.</param>
internal sealed class LoweredProgram(
    IReadOnlyList<BoundDeclaredType> types,
    BoundTopLevelProperties properties,
    IReadOnlyList<BoundFunction> functions,
    BoundFunction? mainFunction,
    string @namespace)
{
    /// <summary>
    /// Gets each type that the program declares, in source order, with its initializers,
    /// the bodies of its constructors and their parameter defaults lowered.
    /// </summary>
    public IReadOnlyList<BoundDeclaredType> Types { get; } = types;

    /// <summary>
    /// Gets the properties at the top level, with their initializers lowered.
    /// </summary>
    public BoundTopLevelProperties Properties { get; } = properties;

    /// <summary>
    /// Gets every function, with its body and parameter defaults lowered: those that the program
    /// declares, in source order, and then the <see cref="GeneratedMethods"/> of its types.
    /// </summary>
    public IReadOnlyList<BoundFunction> Functions { get; } = functions;

    /// <summary>
    /// Gets the Main function, if found.
    /// </summary>
    public BoundFunction? MainFunction { get; } = mainFunction;

    /// <summary>
    /// Gets the namespace the program is emitted in, or an empty string for the root one.
    /// </summary>
    public string Namespace { get; } = @namespace;

    /// <summary>
    /// Gets where the program names something that does not exist, such as a function, member, type or variable, which has been reported.
    /// A call that has such a name in what it calls may be meant to never return. There are none in a program without errors.
    /// </summary>
    public IReadOnlySet<TextSpan> NonexistentNames { get; init; } = FrozenSet<TextSpan>.Empty;

    /// <summary>
    /// Returns the program with every body, initializer and parameter default rewritten by <paramref name="rewriter"/>.
    /// </summary>
    public LoweredProgram RewriteWith(BoundTreeRewriter rewriter)
    {
        var functions = new List<BoundFunction>(Functions.Count);
        BoundFunction? main = null;
        foreach (var function in Functions)
        {
            var rewritten = new BoundFunction(
                function.Symbol, function.Parameters, function.Body is { } body ? rewriter.RewriteBlock(body) : null, RewriteDefaults(function), function.DefaultConstants);
            functions.Add(rewritten);
            if (function == MainFunction)
                main = rewritten;
        }

        return new LoweredProgram(
            [.. Types.Select(type => type.Rewrite(rewriter.RewriteBlock, RewriteDefaults))],
            Properties with { Initializers = rewriter.RewriteBlock(Properties.Initializers) },
            functions,
            main,
            Namespace)
        {
            NonexistentNames = NonexistentNames,
        };

        IReadOnlyList<BoundExpression?> RewriteDefaults(BoundCallable callable)
            => [.. callable.Defaults.Select(value => value is null ? null : rewriter.RewriteExpression(value))];
    }
}
