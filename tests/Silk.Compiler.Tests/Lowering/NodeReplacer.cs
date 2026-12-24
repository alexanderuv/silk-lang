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
    private readonly Func<BoundIfExpression, BoundExpression?> _forIf;

    private NodeReplacer(Func<BoundLiteralExpression, BoundExpression?> forLiteral, Func<BoundIfExpression, BoundExpression?> forIf)
    {
        _forLiteral = forLiteral;
        _forIf = forIf;
    }

    /// <summary>
    /// Lowers <paramref name="program"/> and replaces, in the function bodies, each literal and each
    /// conditional for which <paramref name="forLiteral"/> or <paramref name="forIf"/> returns
    /// another expression. The defaults of parameters stay as they are.
    /// </summary>
    public static LoweredProgram Lower(
        BoundProgram program,
        Func<BoundLiteralExpression, BoundExpression?>? forLiteral = null,
        Func<BoundIfExpression, BoundExpression?>? forIf = null)
    {
        var lowered = Lowerer.Lower(program);
        var replacer = new NodeReplacer(forLiteral ?? (static _ => null), forIf ?? (static _ => null));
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

    protected internal override BoundNode VisitIfExpression(BoundIfExpression node) => _forIf(node) ?? base.VisitIfExpression(node);
}
