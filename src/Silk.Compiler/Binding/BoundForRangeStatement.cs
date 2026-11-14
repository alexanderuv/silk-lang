using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>for</c> loop over an integer range (<c>a...b</c> or <c>a..&lt;b</c>). Both bounds
/// are evaluated once, in order, before the first iteration, and the loop variable
/// takes each value of the range in increasing order without ever overflowing.
/// </summary>
/// <remarks>
/// The lowerer rewrites it into a counting <see cref="BoundDoWhileStatement"/>, so it
/// never reaches the emitter.
/// </remarks>
internal sealed class BoundForRangeStatement : BoundStatement
{
    public BoundForRangeStatement(
        SyntaxNode syntax,
        LoopTarget target,
        VariableSymbol variable,
        BoundExpression lower,
        BoundExpression upper,
        bool isInclusive,
        BoundBlockStatement body)
    {
        Syntax = syntax;
        Target = target;
        Variable = variable;
        Lower = lower;
        Upper = upper;
        IsInclusive = isInclusive;
        Body = body;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitForRangeStatement(this);

    /// <summary>
    /// Gets the loop's identity as the target of <c>break</c> and <c>continue</c>.
    /// </summary>
    public LoopTarget Target { get; }

    /// <summary>
    /// Gets the immutable loop variable, of the range's element type.
    /// </summary>
    public VariableSymbol Variable { get; }

    /// <summary>
    /// Gets the first value of the range, of the element type.
    /// </summary>
    public BoundExpression Lower { get; }

    /// <summary>
    /// Gets the range's end, of the element type: its last value if
    /// <see cref="IsInclusive"/>, otherwise the first value past it.
    /// </summary>
    public BoundExpression Upper { get; }

    /// <summary>
    /// Gets whether the range includes <see cref="Upper"/> (<c>...</c>) or not (<c>..&lt;</c>).
    /// </summary>
    public bool IsInclusive { get; }

    /// <summary>
    /// Gets the loop body.
    /// </summary>
    public BoundBlockStatement Body { get; }
}
