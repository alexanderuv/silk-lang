using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Creates an array of zero values. The lowerer makes it for copies of structs that are chosen by an
/// index when the program runs (see <see cref="PropertyCopies"/>).
/// </summary>
/// <param name="syntax">The syntax that the array is needed for.</param>
/// <param name="type">The type of the array.</param>
/// <param name="length">The number of elements.</param>
internal sealed class BoundArrayCreationExpression(SyntaxNode syntax, ArrayTypeSymbol type, int length) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitArrayCreationExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitArrayCreationExpression(this);

    /// <summary>
    /// Gets the type of the elements.
    /// </summary>
    public TypeSymbol ElementType { get; } = type.ElementType;

    /// <summary>
    /// Gets the number of elements.
    /// </summary>
    public int Length { get; } = length;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}
