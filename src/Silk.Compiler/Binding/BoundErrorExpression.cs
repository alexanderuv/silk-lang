using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents an error expression used for error recovery during binding.
/// </summary>
internal sealed class BoundErrorExpression(SyntaxNode? syntax) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <summary>
    /// Gets whether this stands for a statement the parser abandoned, rather than an
    /// expression the binder rejected. What an abandoned statement would have done is unknown.
    /// </summary>
    public bool IsAbandonedStatement => Syntax is Syntax.Nodes.Expressions.ErrorExpression;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
