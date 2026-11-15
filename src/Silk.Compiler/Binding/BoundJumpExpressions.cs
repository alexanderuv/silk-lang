using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>break</c> or <c>break@label</c>: leaves <see cref="Target"/>. Its type is <c>Nothing</c>.
/// </summary>
internal sealed class BoundBreakExpression(SyntaxNode syntax, LoopTarget target) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBreakExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitBreakExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitBreakExpression(this);

    /// <summary>
    /// Gets the loop to leave.
    /// </summary>
    public LoopTarget Target { get; } = target;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}

/// <summary>
/// <c>continue</c> or <c>continue@label</c>: skips to the next iteration of
/// <see cref="Target"/>, through its condition (or, for <c>for</c>, its step). Its
/// type is <c>Nothing</c>.
/// </summary>
internal sealed class BoundContinueExpression(SyntaxNode syntax, LoopTarget target) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitContinueExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitContinueExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitContinueExpression(this);

    /// <summary>
    /// Gets the loop to continue.
    /// </summary>
    public LoopTarget Target { get; } = target;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}
