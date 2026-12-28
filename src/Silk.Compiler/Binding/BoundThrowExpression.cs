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
    /// Gets the thrown object, already converted to <c>Exception</c> unless it is the <see cref="CaughtVariable"/>.
    /// </summary>
    public BoundExpression Exception { get; } = exception;

    /// <summary>
    /// Gets the variable of an enclosing <c>catch</c> whose exception is thrown again, with its original stack trace (rule 6.23.1), or
    /// <see langword="null"/> if this throws something else.
    /// </summary>
    public VariableSymbol? CaughtVariable => Exception is BoundVariableExpression { Variable: { IsCatchVariable: true } variable } ? variable : null;

    /// <summary>
    /// Gets <c>Nothing</c>, or the error type if the operand is missing or never gives an exception, because it is of type <c>Nothing</c>
    /// itself. That has been reported, so nothing more is reported about the value. The jump still counts.
    /// </summary>
    public override TypeSymbol Type
        => Syntax is ThrowExpression { Expression: ErrorExpression } || Exception.Type == TypeSymbol.Nothing ? TypeSymbol.Error : TypeSymbol.Nothing;
}
