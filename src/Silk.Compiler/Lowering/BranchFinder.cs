using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Finds out whether the IL of a lowered expression branches, for <see cref="BranchHoister"/>.
/// </summary>
/// <remarks>
/// A <c>return</c>, <c>throw</c>, <c>break</c> or <c>continue</c> alone is no such branch: it takes everything off
/// the stack first, and nothing uses the address afterwards. Neither is a call that never returns, which a <c>throw</c> follows.
/// </remarks>
internal sealed class BranchFinder : BoundTreeWalker
{
    private bool _isFound;

    private BranchFinder()
    {
    }

    /// <summary>
    /// Gets whether <paramref name="expression"/>, which is lowered, branches.
    /// </summary>
    public static bool Branches(BoundExpression expression)
    {
        var finder = new BranchFinder();
        finder.Visit(expression);
        return finder._isFound;
    }

    /// <summary>
    /// Visits <paramref name="node"/>, unless a branch has been found already.
    /// </summary>
    protected internal override object? Visit(BoundNode node) => _isFound ? null : base.Visit(node);

    /// <inheritdoc/>
    protected internal override object? VisitIfExpression(BoundIfExpression node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitNotNullExpression(BoundNotNullExpression node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitCoalesceExpression(BoundCoalesceExpression node) => Find();

    /// <inheritdoc/>
    protected internal override object? VisitTryExpression(BoundTryExpression node) => Find();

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

    /// <summary>
    /// A cast to an integer type or an enum tests the object first.
    /// </summary>
    protected internal override object? VisitCastExpression(BoundCastExpression node)
        => node.NeedsTypeTest ? Find() : base.VisitCastExpression(node);

    private object? Find()
    {
        _isFound = true;
        return null;
    }
}
