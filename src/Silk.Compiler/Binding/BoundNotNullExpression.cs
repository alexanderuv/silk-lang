using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The value of <see cref="Operand"/>, which throws <c>System.NullReferenceException</c> if that is null: <c>a!!</c>
/// (rules 7.8 and 7.9), or <c>x as T</c> of a value that may be null, whose operand is the cast to <c>T?</c> (rule 3.15.1).
/// After lowering, also a call of <c>ToString()</c>, which has the type <c>String</c> although an override may return null (section 3.1).
/// The operand is evaluated once. After lowering, one of a nullable value type is a local or parameter.
/// </summary>
/// <param name="syntax">The syntax of the expression that needs the value.</param>
/// <param name="operand">The value, of a nullable type unless it is such a call.</param>
internal sealed class BoundNotNullExpression(SyntaxNode syntax, BoundExpression operand) : BoundExpression, ILoweredNode
{
    /// <summary>
    /// The message of the exception.
    /// </summary>
    public const string Message = "A value expected to be non-null was null.";

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitNotNullExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitNotNullExpression(this);

    /// <summary>
    /// Gets the value that may be null.
    /// </summary>
    public BoundExpression Operand { get; } = operand;

    /// <inheritdoc/>
    public override TypeSymbol Type => Operand.Type.NonNullable;
}
