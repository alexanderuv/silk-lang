using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound variable reference expression.
/// </summary>
internal sealed class BoundVariableExpression(SyntaxNode syntax, VariableSymbol variable) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitVariableExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitVariableExpression(this);

    /// <summary>
    /// Gets the variable being referenced.
    /// </summary>
    public VariableSymbol Variable { get; } = variable;

    /// <inheritdoc/>
    public override TypeSymbol Type => Variable.Type;

    /// <inheritdoc/>
    public override bool IsPlace => true;

    /// <inheritdoc/>
    public override bool IsMutablePlace => Variable.IsMutable;
}
