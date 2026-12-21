using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A conversion of <see cref="Operand"/> to <see cref="Type"/> that never loses information:
/// <list type="bullet">
/// <item>a widening of a number or <c>Char</c>, or the promotion of an 8- or 16-bit integer
/// operand to <c>Int</c>;</item>
/// <item>a conversion to <c>Any</c>, a base class or an interface, which boxes a value type and
/// leaves an object as it is;</item>
/// <item>that of an <c>NInt</c> or <c>NUInt</c> to the 64-bit integer whose text it has, which
/// only the lowerer makes.</item>
/// </list>
/// </summary>
internal sealed class BoundConversionExpression(BoundExpression operand, TypeSymbol type) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax => Operand.Syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitConversionExpression(this);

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
