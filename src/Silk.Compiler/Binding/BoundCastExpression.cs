using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The object <see cref="Operand"/> refers to as one of <see cref="Type"/>, which it is known to be:
/// the same object, or, for a value type, the value in the box. Only the lowerer makes it, after a
/// <see cref="BoundTypeTestExpression"/>. A conversion that holds for every value of the type of
/// its operand is a <see cref="BoundConversionExpression"/>.
/// </summary>
internal sealed class BoundCastExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// Creates the cast of <paramref name="operand"/> to <paramref name="type"/>.
    /// </summary>
    /// <param name="syntax">The syntax of the expression that needs the cast.</param>
    /// <param name="operand">The object, of a reference type.</param>
    /// <param name="type">The type of the result.</param>
    /// <exception cref="ArgumentException"><paramref name="operand"/> is of a value type.</exception>
    public BoundCastExpression(SyntaxNode syntax, BoundExpression operand, TypeSymbol type)
    {
        if (operand.Type.IsValueType)
            throw new ArgumentException($"A value of type '{operand.Type.Name}' is not an object.", nameof(operand));

        Syntax = syntax;
        Operand = operand;
        Type = type;
    }

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCastExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitCastExpression(this);

    /// <summary>
    /// Gets the reference to cast.
    /// </summary>
    public BoundExpression Operand { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type { get; }
}
