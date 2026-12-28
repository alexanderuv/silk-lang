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
    /// Gets the thrown object, already converted to <c>Exception</c>.
    /// </summary>
    public BoundExpression Exception { get; } = exception;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}
