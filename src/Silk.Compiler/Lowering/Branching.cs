using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Finds out whether the IL of a lowered expression branches. The JIT of .NET 10 can lose a change
/// of a struct whose address is on the evaluation stack across a branch, so the lowerer evaluates
/// an expression that branches before the address is taken (runtime semantics 11.5).
/// </summary>
/// <remarks>
/// A <c>return</c>, <c>break</c> or <c>continue</c> alone is no such branch: it takes everything off
/// the stack first, and nothing uses the address afterwards.
/// </remarks>
internal sealed class Branching : BoundTreeWalker
{
    private bool _isFound;

    private Branching()
    {
    }

    /// <summary>
    /// Gets whether <paramref name="expression"/>, which is lowered, branches.
    /// </summary>
    public static bool IsIn(BoundExpression expression)
    {
        var branching = new Branching();
        branching.Visit(expression);
        return branching._isFound;
    }

    /// <inheritdoc/>
    protected internal override object? VisitIfExpression(BoundIfExpression node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitCoalesceExpression(BoundCoalesceExpression node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitWhileStatement(BoundWhileStatement node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitDoWhileStatement(BoundDoWhileStatement node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitBinaryExpression(BoundBinaryExpression node)
        => node.Operator.Kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr
            ? Find()
            : base.VisitBinaryExpression(node);

    /// <summary>
    /// A floating-point number is compared with the limits of an 8- or 16-bit integer type.
    /// </summary>
    protected internal override object? VisitConversionExpression(BoundConversionExpression node)
        => node is { Type.IsNarrowInteger: true, Operand.Type.NumericKind: NumericKind.FloatingPoint }
            ? Find()
            : base.VisitConversionExpression(node);

    private object? Find()
    {
        _isFound = true;
        return null;
    }
}
