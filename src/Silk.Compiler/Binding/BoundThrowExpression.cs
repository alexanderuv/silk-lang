using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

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

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}
