using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A call to <c>System.Convert.ToString(operand, CultureInfo.InvariantCulture)</c>,
/// which the lowerer makes to turn a number or a <c>Char</c> into text, so the text
/// does not depend on the machine's locale. The binder never produces it.
/// </summary>
internal sealed class BoundConvertToStringExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// Creates the conversion of <paramref name="operand"/> to text.
    /// </summary>
    /// <param name="syntax">The syntax of the expression whose text is needed.</param>
    /// <param name="operand">The value to convert, of a type whose conversion is
    /// <see cref="ToStringConversion.InvariantCulture"/>.</param>
    /// <exception cref="ArgumentException">The type of <paramref name="operand"/> does not convert with the invariant culture.</exception>
    public BoundConvertToStringExpression(SyntaxNode syntax, BoundExpression operand)
    {
        if (operand.Type.ToStringConversion != ToStringConversion.InvariantCulture)
            throw new ArgumentException($"A value of type '{operand.Type.Name}' does not convert with the invariant culture.", nameof(operand));

        Syntax = syntax;
        Operand = operand;
    }

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitConvertToStringExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitConvertToStringExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitConvertToStringExpression(this);

    /// <summary>
    /// Gets the value to convert, whose type picks the <c>Convert.ToString</c> overload.
    /// </summary>
    public BoundExpression Operand { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.String;
}
