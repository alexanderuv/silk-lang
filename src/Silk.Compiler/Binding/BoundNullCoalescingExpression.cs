using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The choice <c>a ?? b</c>: <see cref="Value"/>, which uses <see cref="Present"/>, if <see cref="Left"/> has a value, and
/// otherwise <see cref="Right"/> (rules 7.6 and 7.7). The lowerer replaces it with a test for null.
/// </summary>
/// <param name="syntax">The syntax of the choice.</param>
/// <param name="left">The value before the <c>??</c>, which may be null.</param>
/// <param name="present">The local that holds the value of <paramref name="left"/> once it is known not to be null.</param>
/// <param name="value">The value of <paramref name="present"/>, converted to the type of the choice.</param>
/// <param name="right">The value after the <c>??</c>, of the same type, or a jump.</param>
internal sealed class BoundNullCoalescingExpression(
    SyntaxNode syntax, BoundExpression left, VariableSymbol present, BoundExpression value, BoundExpression right) : BoundExpression
{
    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitNullCoalescingExpression(this);

    /// <summary>
    /// Gets the value before the <c>??</c>, which is evaluated once.
    /// </summary>
    public BoundExpression Left { get; } = left;

    /// <summary>
    /// Gets the local, of a type without <c>?</c>, that <see cref="Value"/> uses for the value of <see cref="Left"/>.
    /// </summary>
    public VariableSymbol Present { get; } = present;

    /// <summary>
    /// Gets the value of the choice if <see cref="Left"/> is not null.
    /// </summary>
    public BoundExpression Value { get; } = value;

    /// <summary>
    /// Gets the value after the <c>??</c>, which is evaluated only if <see cref="Left"/> is null.
    /// </summary>
    public BoundExpression Right { get; } = right;

    /// <inheritdoc/>
    public override TypeSymbol Type => Value.Type;
}
