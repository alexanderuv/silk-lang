using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>while</c> loop: the condition is tested before each iteration.
/// </summary>
internal sealed class BoundWhileStatement : BoundStatement
{
    public BoundWhileStatement(SyntaxNode syntax, LoopTarget target, BoundExpression condition, BoundBlockStatement body)
    {
        Syntax = syntax;
        Target = target;
        Condition = condition;
        Body = body;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitWhileStatement(this);

    /// <summary>
    /// Gets the loop's identity as the target of <c>break</c> and <c>continue</c>.
    /// </summary>
    public LoopTarget Target { get; }

    /// <summary>
    /// Gets the condition, of type <c>Bool</c>.
    /// </summary>
    public BoundExpression Condition { get; }

    /// <summary>
    /// Gets the loop body.
    /// </summary>
    public BoundBlockStatement Body { get; }
}
