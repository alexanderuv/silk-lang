using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// An implicit numeric conversion of <see cref="Operand"/> to <see cref="Type"/>,
/// inserted by the binder. It never loses information: it is a widening
/// conversion, or the promotion of an 8- or 16-bit integer operand to <c>Int</c>.
/// </summary>
internal sealed class BoundConversionExpression(BoundExpression operand, TypeSymbol type) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax => Operand.Syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitConversionExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitConversionExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitConversionExpression(this);

    /// <summary>
    /// Gets the expression being converted.
    /// </summary>
    public BoundExpression Operand { get; } = operand;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;

    /// <inheritdoc/>
    /// <remarks>
    /// Every implicit conversion to a numeric type widens, so converting the operand's
    /// constant gives exactly the value the conversion computes at run time.
    /// </remarks>
    public override ConstantValue? ConstantValue
        => Type is PrimitiveTypeSymbol { IsNumeric: true } numeric && Operand.ConstantValue is { } constant
            ? constant.ConvertTo(numeric.SpecialType)
            : null;
}
