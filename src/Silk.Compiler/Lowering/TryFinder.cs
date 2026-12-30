using Silk.Compiler.Binding;

namespace Silk.Compiler.Lowering;

internal sealed class TryFinder : BoundTreeWalker
{
    private bool _isFound;

    private TryFinder()
    {
    }

    public static bool ContainsTry(BoundExpression expression)
    {
        var finder = new TryFinder();
        finder.Visit(expression);
        return finder._isFound;
    }

    protected internal override object? Visit(BoundNode node) => _isFound ? null : base.Visit(node);

    protected internal override object? VisitTryExpression(BoundTryExpression node)
    {
        _isFound = true;
        return null;
    }
}
