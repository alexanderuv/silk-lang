using Silk.Compiler.Binding;

namespace Silk.Compiler.Lowering;

/// <summary>
/// A program in the form that the emitter takes. The type does not check that every node has been lowered: visiting one
/// that hasn't fails.
/// </summary>
internal sealed class LoweredProgram(
    IReadOnlyList<BoundDeclaredType> types,
    BoundTopLevelProperties properties,
    IReadOnlyList<BoundFunction> functions,
    BoundFunction? mainFunction,
    string @namespace)
{
    public IReadOnlyList<BoundDeclaredType> Types { get; } = types;

    public BoundTopLevelProperties Properties { get; } = properties;

    /// <summary>
    /// Gets the functions that the program declares, in source order, and then the <see cref="GeneratedMethods"/> of
    /// its types.
    /// </summary>
    public IReadOnlyList<BoundFunction> Functions { get; } = functions;

    public BoundFunction? MainFunction { get; } = mainFunction;

    public string Namespace { get; } = @namespace;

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
            Namespace);

        IReadOnlyList<BoundExpression?> RewriteDefaults(BoundCallable callable)
            => [.. callable.Defaults.Select(value => value is null ? null : rewriter.RewriteExpression(value))];
    }
}
