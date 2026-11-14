using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// An implicit numeric conversion of <see cref="Operand"/> to <see cref="Type"/>,
/// inserted by the binder. It never loses information: it is a widening
/// conversion, or the promotion of an 8- or 16-bit integer operand to <c>Int</c>.
/// </summary>
internal sealed class BoundConversionExpression : BoundExpression
{
    public BoundConversionExpression(BoundExpression operand, TypeSymbol type)
    {
        Operand = operand;
        Type = type;
    }

    public override SyntaxNode? Syntax => Operand.Syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitConversionExpression(this);

    /// <summary>
    /// Gets the expression being converted.
    /// </summary>
    public BoundExpression Operand { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type { get; }
}
