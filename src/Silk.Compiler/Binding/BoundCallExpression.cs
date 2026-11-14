using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function call expression.
/// </summary>
internal sealed class BoundCallExpression : BoundExpression
{
    public BoundCallExpression(SyntaxNode syntax, FunctionSymbol function, IReadOnlyList<BoundExpression> arguments)
    {
        Syntax = syntax;
        Function = function;
        Arguments = arguments;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCallExpression(this);

    /// <summary>
    /// Gets the function being called.
    /// </summary>
    public FunctionSymbol Function { get; }

    /// <summary>
    /// Gets the bound arguments.
    /// </summary>
    public IReadOnlyList<BoundExpression> Arguments { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => Function.ReturnType;
}
