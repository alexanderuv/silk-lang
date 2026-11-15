using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>do-while</c> loop: the body runs once, then again for as long as the
/// condition, tested after each iteration, holds.
/// </summary>
internal sealed class BoundDoWhileStatement(
    SyntaxNode syntax,
    LoopTarget target,
    BoundBlockStatement body,
    BoundExpression condition) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitDoWhileStatement(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitDoWhileStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitDoWhileStatement(this);

    /// <summary>
    /// Gets the loop's identity as the target of <c>break</c> and <c>continue</c>.
    /// </summary>
    public LoopTarget Target { get; } = target;

    /// <summary>
    /// Gets the loop body.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;

    /// <summary>
    /// Gets the condition, of type <c>Bool</c>. The body's locals are not in scope in it.
    /// </summary>
    public BoundExpression Condition { get; } = condition;
}
