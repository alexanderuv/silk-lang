using System.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Reads an element of an array. A use of an indexer is a call of its getter instead.
/// </summary>
/// <param name="syntax">The syntax of the read.</param>
/// <param name="array">The array, which is evaluated before the index.</param>
/// <param name="index">The index, already an <c>Int</c>.</param>
internal sealed class BoundElementExpression(SyntaxNode syntax, BoundExpression array, BoundExpression index) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitElementExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitElementExpression(this);

    /// <summary>
    /// Gets the array.
    /// </summary>
    public BoundExpression Array { get; } = array;

    /// <summary>
    /// Gets the index, an <c>Int</c>.
    /// </summary>
    public BoundExpression Index { get; } = index;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = array.Type is ArrayTypeSymbol { ElementValueType: var elementType }
        ? elementType
        : throw new UnreachableException($"A value of type '{array.Type.Name}' has no elements.");

    /// <inheritdoc/>
    public override bool IsPlace => true;

    /// <summary>
    /// Gets whether a struct may change here, which it may in every array, whatever holds the
    /// array (rule 4.4).
    /// </summary>
    public override bool IsMutablePlace => true;
}
