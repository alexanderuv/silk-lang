using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>break</c> or <c>break@label</c>: leaves <see cref="Target"/>. Its type is <c>Nothing</c>.
/// </summary>
internal sealed class BoundBreakExpression : BoundExpression
{
    public BoundBreakExpression(SyntaxNode syntax, LoopTarget target)
    {
        Syntax = syntax;
        Target = target;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBreakExpression(this);

    /// <summary>
    /// Gets the loop to leave.
    /// </summary>
    public LoopTarget Target { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}

/// <summary>
/// <c>continue</c> or <c>continue@label</c>: skips to the next iteration of
/// <see cref="Target"/>, through its condition (or, for <c>for</c>, its step). Its
/// type is <c>Nothing</c>.
/// </summary>
internal sealed class BoundContinueExpression : BoundExpression
{
    public BoundContinueExpression(SyntaxNode syntax, LoopTarget target)
    {
        Syntax = syntax;
        Target = target;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitContinueExpression(this);

    /// <summary>
    /// Gets the loop to continue.
    /// </summary>
    public LoopTarget Target { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}
