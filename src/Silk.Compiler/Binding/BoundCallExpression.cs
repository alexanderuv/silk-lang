using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function call expression.
/// </summary>
internal sealed class BoundCallExpression(
    SyntaxNode syntax,
    FunctionSymbol function,
    IReadOnlyList<BoundExpression> arguments)
    : BoundExpression
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCallExpression(this);

    /// <summary>
    /// Gets the function being called.
    /// </summary>
    public FunctionSymbol Function { get; } = function;

    /// <summary>
    /// Gets the bound arguments.
    /// </summary>
    public IReadOnlyList<BoundExpression> Arguments { get; } = arguments;

    /// <inheritdoc/>
    public override TypeSymbol Type => Function.ReturnType;
}
