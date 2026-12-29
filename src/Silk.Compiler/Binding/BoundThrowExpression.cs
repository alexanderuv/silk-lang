using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>throw exception</c>. It never completes normally, so its type is <c>Nothing</c> (rule 5.14).
/// </summary>
internal sealed class BoundThrowExpression(SyntaxNode syntax, BoundExpression exception, bool lacksException = false) : BoundExpression, ILoweredNode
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
    /// Gets whether the operand is a statement or a value that is no exception, written on a later line, and so was not meant to be thrown.
    /// </summary>
    public bool LacksException { get; } = lacksException;

    /// <summary>
    /// Gets whether the operand has type <c>Nothing</c>, or is a rejected call of a function that may never return. It was probably meant to
    /// be the next statement, which would have ended the path.
    /// </summary>
    public bool LosesJump => Exception.Type == TypeSymbol.Nothing || Exception is BoundErrorExpression { Kind: BoundErrorKind.AbandonedStatement };

    /// <summary>
    /// Gets <c>Nothing</c>, or the error type if the operand is missing or can be no exception, because it is another <c>throw</c>, of
    /// type <c>Nothing</c> or not meant as one (<see cref="LacksException"/>). That has been reported, so nothing more is reported about the
    /// value. The jump still counts.
    /// </summary>
    public override TypeSymbol Type
        => LacksException || Syntax is ThrowExpression { Expression: ErrorExpression } || Exception is BoundThrowExpression || Exception.Type == TypeSymbol.Nothing
            ? TypeSymbol.Error
            : TypeSymbol.Nothing;
}
