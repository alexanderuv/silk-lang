using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>throw exception</c>, or <c>throw</c> alone. It never completes normally, so its type is <c>Nothing</c> (rule 5.14).
/// </summary>
internal sealed class BoundThrowExpression(SyntaxNode syntax, BoundExpression? exception) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitThrowExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitThrowExpression(this);

    /// <summary>
    /// Gets the thrown object, already converted to <c>Exception</c>, or <see langword="null"/> if this throws the exception of the
    /// innermost <c>catch</c> around it again, with its original stack trace (rule 6.23.1).
    /// </summary>
    public BoundExpression? Exception { get; } = exception;

    /// <summary>
    /// Gets <c>Nothing</c>, or the error type if there is no exception to throw: the operand is missing outside a <c>catch</c> (an error
    /// without syntax), is another <c>throw</c>, or has type <c>Nothing</c>. That has been reported, so nothing more is reported about the value.
    /// The jump still counts.
    /// </summary>
    public override TypeSymbol Type
        => Exception is BoundErrorExpression { Syntax: null } or BoundThrowExpression || Exception?.Type == TypeSymbol.Nothing
            ? TypeSymbol.Error
            : TypeSymbol.Nothing;
}
