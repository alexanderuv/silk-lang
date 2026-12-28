using Silk.Compiler.Binding;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Finds out whether a lowered expression contains a <c>try</c>, for <see cref="BranchHoister"/>.
/// </summary>
internal sealed class TryFinder : BoundTreeWalker
{
    private bool _isFound;

    private TryFinder()
    {
    }

    /// <summary>
    /// Gets whether <paramref name="expression"/>, which is lowered, contains a <c>try</c>.
    /// </summary>
    public static bool ContainsTry(BoundExpression expression)
    {
        var finder = new TryFinder();
        finder.Visit(expression);
        return finder._isFound;
    }

    /// <summary>
    /// Visits <paramref name="node"/>, unless a <c>try</c> has been found already.
    /// </summary>
    protected internal override object? Visit(BoundNode node) => _isFound ? null : base.Visit(node);

    /// <inheritdoc/>
    protected internal override object? VisitTryExpression(BoundTryExpression node)
    {
        _isFound = true;
        return null;
    }
}
