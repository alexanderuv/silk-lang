using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>try</c> with its <c>catch</c> and <c>finally</c> blocks. Its value, if it has one, is that of the <c>try</c> block or of the
/// <c>catch</c> block that handled an exception (rule 5.20), each of which has been converted to its type. It can run only where nothing
/// else is on the evaluation stack (runtime semantics 10.1).
/// </summary>
internal sealed class BoundTryExpression(
    SyntaxNode syntax,
    BoundExpression body,
    IReadOnlyList<BoundCatchClause> catches,
    BoundExpression? @finally,
    TypeSymbol type) : BoundExpression, ILoweredNode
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

    /// <summary>
    /// Gets the block that runs whenever control leaves the <see cref="Body"/> and the <see cref="Catches"/> (rule 6.22), or
    /// <see langword="null"/> if there is none. No jump leads out of it.
    /// </summary>
    public BoundExpression? Finally { get; } = @finally;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}
