using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Whether a value lies in an integer range (<c>in a...b</c>), or not (<c>!in a..&lt;b</c>),
/// as a <c>when</c> condition. The value and both bounds are evaluated once, in that
/// order, and all have the same integer type.
/// </summary>
/// <remarks>
/// The lowerer rewrites it into comparisons of locals, so it never reaches the emitter.
/// </remarks>
internal sealed class BoundRangeTestExpression : BoundExpression
{
    public BoundRangeTestExpression(
        SyntaxNode syntax,
        BoundExpression value,
        BoundExpression lower,
        BoundExpression upper,
        bool isInclusive,
        bool isNegated)
    {
        Syntax = syntax;
        Value = value;
        Lower = lower;
        Upper = upper;
        IsInclusive = isInclusive;
        IsNegated = isNegated;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitRangeTestExpression(this);

    /// <summary>
    /// Gets the value being tested.
    /// </summary>
    public BoundExpression Value { get; }

    /// <summary>
    /// Gets the range's first value.
    /// </summary>
    public BoundExpression Lower { get; }

    /// <summary>
    /// Gets the range's end: its last value if <see cref="IsInclusive"/>, otherwise
    /// the first value past it.
    /// </summary>
    public BoundExpression Upper { get; }

    /// <summary>
    /// Gets whether the range includes <see cref="Upper"/>.
    /// </summary>
    public bool IsInclusive { get; }

    /// <summary>
    /// Gets whether the test is negated (<c>!in</c>).
    /// </summary>
    public bool IsNegated { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Bool;
}
