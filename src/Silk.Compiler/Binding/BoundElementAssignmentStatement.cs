using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Stores a value in an element of an array. An assignment through an indexer is a call of its
/// setter instead.
/// </summary>
/// <param name="syntax">The syntax of the assignment.</param>
/// <param name="array">The array, which is evaluated before the index.</param>
/// <param name="index">The index, already an <c>Int</c>, which is evaluated before the value.</param>
/// <param name="value">The value being stored, already of the type of the elements.</param>
internal sealed class BoundElementAssignmentStatement(
    SyntaxNode syntax,
    BoundExpression array,
    BoundExpression index,
    BoundExpression value) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitElementAssignmentStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitElementAssignmentStatement(this);

    /// <summary>
    /// Gets the array.
    /// </summary>
    public BoundExpression Array { get; } = array;

    /// <summary>
    /// Gets the index, an <c>Int</c>.
    /// </summary>
    public BoundExpression Index { get; } = index;

    /// <summary>
    /// Gets the value being stored, already of the type of the elements.
    /// </summary>
    public BoundExpression Value { get; } = value;
}
