using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Finds out whether the IL of a lowered expression branches. A <c>return</c>, <c>throw</c>, <c>break</c> or
/// <c>continue</c> alone doesn't count, because nothing uses the stack after it.
/// </summary>
internal sealed class BranchFinder : BoundTreeWalker
{
    private bool _isFound;

    private BranchFinder()
    {
    }

    public static bool Branches(BoundExpression expression)
    {
        var finder = new BranchFinder();
        finder.Visit(expression);
        return finder._isFound;
    }

    protected internal override object? Visit(BoundNode node) => _isFound ? null : base.Visit(node);

    protected internal override object? VisitIfExpression(BoundIfExpression node) => Find();

    protected internal override object? VisitNotNullExpression(BoundNotNullExpression node) => Find();

    protected internal override object? VisitCoalesceExpression(BoundCoalesceExpression node) => Find();

    protected internal override object? VisitTryExpression(BoundTryExpression node) => Find();

    protected internal override object? VisitWhileStatement(BoundWhileStatement node) => Find();

    protected internal override object? VisitDoWhileStatement(BoundDoWhileStatement node) => Find();

    protected internal override object? VisitBinaryExpression(BoundBinaryExpression node)
        => node.Operator.Kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr
            ? Find()
            : base.VisitBinaryExpression(node);

    /// <summary>A floating-point number is compared with the limits of an 8- or 16-bit integer type.</summary>
    protected internal override object? VisitConversionExpression(BoundConversionExpression node)
        => node is { Type.IsNarrowInteger: true, Operand.Type.NumericKind: NumericKind.FloatingPoint }
            ? Find()
            : base.VisitConversionExpression(node);

    /// <summary>A cast to an integer type or an enum tests the object first.</summary>
    protected internal override object? VisitCastExpression(BoundCastExpression node)
        => node.NeedsTypeTest ? Find() : base.VisitCastExpression(node);

    private object? Find()
    {
        _isFound = true;
        return null;
    }
}
