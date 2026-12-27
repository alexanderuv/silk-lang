using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The value of <see cref="Operand"/>, which may be null, as one of the type without the <c>?</c>. Null throws
/// <c>System.NullReferenceException</c> (rules 3.15.1 and 7.9). The lowerer stores an operand of a value type in a local first.
/// </summary>
/// <param name="syntax">The syntax of the expression that needs the value.</param>
/// <param name="operand">The value of a nullable type.</param>
internal sealed class BoundNullAssertionExpression(SyntaxNode syntax, BoundExpression operand) : BoundExpression, ILoweredNode
{
    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitNullAssertionExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitNullAssertionExpression(this);

    /// <summary>
    /// Gets the value that may be null, which is evaluated once.
    /// </summary>
    public BoundExpression Operand { get; } = operand;

    /// <inheritdoc/>
    public override TypeSymbol Type => Operand.Type.NonNullable;
}
