using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>try</c> with its <c>catch</c> blocks. It is a statement, so it has no value and runs where nothing else
/// is on the evaluation stack (runtime semantics 10.1).
/// </summary>
internal sealed class BoundTryExpression(
    SyntaxNode syntax,
    BoundExpression body,
    IReadOnlyList<BoundCatchClause> catches) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitTryExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitTryExpression(this);

    /// <summary>
    /// Gets the block whose exceptions the <see cref="Catches"/> handle.
    /// </summary>
    public BoundExpression Body { get; } = body;

    /// <summary>
    /// Gets the <c>catch</c> blocks in source order. The first whose type matches handles an exception.
    /// </summary>
    public IReadOnlyList<BoundCatchClause> Catches { get; } = catches;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Unit;
}
