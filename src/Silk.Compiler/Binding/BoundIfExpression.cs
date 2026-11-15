using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// An <c>if</c>, as a statement or as an expression. As a statement its type is
/// <c>Unit</c> and <see cref="Else"/> is optional; as an expression both branches
/// are present and its type is the unification of their types.
/// </summary>
internal sealed class BoundIfExpression(
    SyntaxNode syntax,
    BoundExpression condition,
    BoundExpression then,
    BoundExpression? @else,
    TypeSymbol type) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitIfExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitIfExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitIfExpression(this);

    /// <summary>
    /// Gets the condition, of type <c>Bool</c>.
    /// </summary>
    public BoundExpression Condition { get; } = condition;

    /// <summary>
    /// Gets the branch taken when the condition is true.
    /// </summary>
    public BoundExpression Then { get; } = then;

    /// <summary>
    /// Gets the branch taken when the condition is false (a block, or the nested
    /// <c>if</c> of an <c>else if</c>), or <see langword="null"/> if there is none.
    /// </summary>
    public BoundExpression? Else { get; } = @else;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}
