using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound assignment expression.
/// </summary>
public sealed class BoundAssignmentExpression : BoundExpression
{
    public BoundAssignmentExpression(SyntaxNode syntax, VariableSymbol variable, BoundExpression expression)
    {
        Syntax = syntax;
        Variable = variable;
        Expression = expression;
    }

    public override SyntaxNode? Syntax { get; }

    /// <summary>
    /// Gets the variable being assigned to.
    /// </summary>
    public VariableSymbol Variable { get; }

    /// <summary>
    /// Gets the expression being assigned.
    /// </summary>
    public BoundExpression Expression { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => Expression.Type;
}
