using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>return</c> or <c>return value</c>. It never completes normally, so its type
/// is <c>Nothing</c> (rule 5.13) and it may appear wherever a value is expected.
/// </summary>
internal sealed class BoundReturnExpression(SyntaxNode syntax, BoundExpression? value) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitReturnExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitReturnExpression(this);

    /// <summary>
    /// Gets the returned value, already of the function's return type, or
    /// <see langword="null"/> in a <c>Unit</c> function.
    /// </summary>
    public BoundExpression? Value { get; } = value;

    /// <summary>
    /// Gets whether it has no value in a function that does not return <c>Unit</c>, which has been reported.
    /// </summary>
    public bool LacksValue { get; init; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Nothing;
}
