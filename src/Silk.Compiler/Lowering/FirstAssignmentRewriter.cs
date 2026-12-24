using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Rewrites the first assignment of a property that a subclass can override, in the code that creates the object: it
/// stores in the backing field, where a call of the setter would run the override before the subclass has its own
/// properties (rule 4.22.4). Any other setter does the same as the store, so its calls stay.
/// </summary>
/// <remarks>
/// It runs after flow analysis, which finds the assignments.
/// </remarks>
/// <param name="assignments">The calls of the setters.</param>
internal sealed class FirstAssignmentRewriter(IReadOnlySet<BoundCallExpression> assignments) : BoundTreeRewriter
{
    private readonly IReadOnlySet<BoundCallExpression> _assignments = assignments;

    /// <summary>
    /// Returns <paramref name="program"/>, which has no errors, with <paramref name="assignments"/>, calls of setters
    /// in the code that creates its objects, rewritten.
    /// </summary>
    public static LoweredProgram Rewrite(LoweredProgram program, IReadOnlySet<BoundCallExpression> assignments)
    {
        if (assignments.Count == 0)
            return program;

        var rewriter = new FirstAssignmentRewriter(assignments);
        return new LoweredProgram(
            [.. program.Types.Select(type => type.Rewrite(rewriter.RewriteBlock, static constructor => constructor.Defaults))],
            program.Properties,
            program.Functions,
            program.MainFunction,
            program.Namespace);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitExpressionStatement(BoundExpressionStatement node)
        => node.Expression is BoundCallExpression { Function: AccessorSymbol { Property: var property } } call && _assignments.Contains(call)
            ? new BoundFieldAssignmentStatement(call.Syntax, property.BackingField, call.Receiver, RewriteExpression(call.Arguments[0]))
            : base.VisitExpressionStatement(node);

    /// <inheritdoc/>
    protected internal override BoundNode VisitCallExpression(BoundCallExpression node)
    {
        Debug.Assert(!_assignments.Contains(node), "An assignment is a statement.");
        return base.VisitCallExpression(node);
    }
}
