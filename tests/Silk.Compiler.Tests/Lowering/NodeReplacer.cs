using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Testing;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// Puts lowered nodes in a program that no source makes the lowerer put there, to test the phases
/// after it with every use of a node that it may have.
/// </summary>
internal sealed class NodeReplacer : BoundTreeRewriter
{
    private readonly Func<BoundLiteralExpression, BoundExpression?> _forLiteral;

    private NodeReplacer(Func<BoundLiteralExpression, BoundExpression?> forLiteral) => _forLiteral = forLiteral;

    /// <summary>
    /// Lowers <paramref name="program"/> and replaces, in the function bodies, each literal for which
    /// <paramref name="forLiteral"/> returns another expression. The defaults of parameters stay as they are.
    /// </summary>
    public static LoweredProgram Lower(BoundProgram program, Func<BoundLiteralExpression, BoundExpression?> forLiteral)
    {
        var lowered = Lowerer.Lower(program, []);
        var replacer = new NodeReplacer(forLiteral);
        var functions = lowered.Functions.ToDictionary(function => function, function => new BoundFunction(
            function.Symbol, function.Parameters, function.Body is { } body ? replacer.RewriteBlock(body) : null, function.Defaults, function.DefaultConstants));
        var replaced = new LoweredProgram(
            lowered.Types,
            lowered.Properties,
            [.. lowered.Functions.Select(function => functions[function])],
            lowered.MainFunction is { } main ? functions[main] : null,
            lowered.Namespace);
        LoweredTree.AssertLowered(replaced);
        return replaced;
    }

    protected internal override BoundNode VisitLiteralExpression(BoundLiteralExpression node) => _forLiteral(node) ?? node;
}
