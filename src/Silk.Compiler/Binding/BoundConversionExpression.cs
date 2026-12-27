using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A conversion of <see cref="Operand"/> to <see cref="Type"/>:
/// <list type="bullet">
/// <item>a widening of a number or <c>Char</c>, or the promotion of an 8- or 16-bit integer
/// operand to <c>Int</c>;</item>
/// <item>a conversion to <c>Any</c>, a base class or an interface, which boxes a value type and
/// leaves an object as it is;</item>
/// <item>that of a value of type <c>T</c> or <c>T?</c> to the nullable value type <c>U?</c>, where <c>T</c> converts to <c>U</c>; the
/// lowerer leaves only those of <c>T</c> to <c>T?</c>;</item>
/// <item>that of an array to one that differs in what it says about null, which is the same .NET type;</item>
/// <item>that of an <c>NInt</c> or <c>NUInt</c> to the 64-bit integer whose text it has, which
/// only the lowerer makes;</item>
/// <item>that of a number to any numeric type, its own included, by a member such as
/// <c>ToInt()</c> (rule 3.8.3), which only the lowerer makes. No other conversion loses information.</item>
/// </list>
/// </summary>
/// <param name="operand">The expression being converted.</param>
/// <param name="type">The type it is converted to.</param>
/// <param name="syntax">The syntax of the conversion, or <see langword="null"/> if it has only that of its operand.</param>
internal sealed class BoundConversionExpression(BoundExpression operand, TypeSymbol type, SyntaxNode? syntax = null) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax ?? operand.Syntax;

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
    /// An implicit conversion to a numeric type widens, so converting the operand's
    /// constant gives exactly the value the conversion computes at run time. One to a nullable type
    /// converts to the type without the <c>?</c>. The value of any other conversion is not known here.
    /// </remarks>
    public override ConstantValue? ConstantValue
        => Type.NonNullable is PrimitiveTypeSymbol target && Operand.ConstantValue is { } constant && Conversions.IsImplicit(Operand.Type, target)
            ? constant.ConvertTo(target.SpecialType)
            : null;
}
