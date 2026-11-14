using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound variable reference expression.
/// </summary>
internal sealed class BoundVariableExpression : BoundExpression
{
    public BoundVariableExpression(SyntaxNode syntax, VariableSymbol variable)
    {
        Syntax = syntax;
        Variable = variable;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitVariableExpression(this);

    /// <summary>
    /// Gets the variable being referenced.
    /// </summary>
    public VariableSymbol Variable { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => Variable.Type;
}
