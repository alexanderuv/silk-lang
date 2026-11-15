using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>while</c> loop: the condition is tested before each iteration.
/// </summary>
internal sealed class BoundWhileStatement(
    SyntaxNode syntax,
    LoopTarget target,
    BoundExpression condition,
    BoundBlockStatement body) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitWhileStatement(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitWhileStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitWhileStatement(this);

    /// <summary>
    /// Gets the loop's identity as the target of <c>break</c> and <c>continue</c>.
    /// </summary>
    public LoopTarget Target { get; } = target;

    /// <summary>
    /// Gets the condition, of type <c>Bool</c>.
    /// </summary>
    public BoundExpression Condition { get; } = condition;

    /// <summary>
    /// Gets the loop body.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;
}
