using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>throw exception</c>. It never completes normally, so its type is <c>Nothing</c> (rule 5.14).
/// </summary>
internal sealed class BoundThrowExpression(SyntaxNode syntax, BoundExpression exception) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitThrowExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitThrowExpression(this);

    /// <summary>
    /// Gets the thrown object, already converted to <c>Exception</c>.
    /// </summary>
    public BoundExpression Exception { get; } = exception;

    /// <summary>
    /// Gets <c>Nothing</c>, or the error type if the operand is missing. The parser has reported that, so nothing more is
    /// reported about the value. The jump still counts.
    /// </summary>
    public override TypeSymbol Type => Syntax is ThrowExpression { Expression: ErrorExpression } ? TypeSymbol.Error : TypeSymbol.Nothing;
}
