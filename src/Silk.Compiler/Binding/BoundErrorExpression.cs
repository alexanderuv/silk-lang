using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents an error expression used for error recovery during binding.
/// </summary>
/// <param name="syntax">
/// The code the error stands for, which the tree has nothing else of, or <see langword="null"/>
/// for an error that takes the place of no code.
/// </param>
/// <param name="hasUnknownOutcome">Whether it stands for code that may do anything, such as a statement the parser abandoned.</param>
internal sealed class BoundErrorExpression(SyntaxNode? syntax, bool hasUnknownOutcome = false) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <summary>
    /// Gets whether this stands for code whose outcome is unknown, rather than for an expression the
    /// binder rejected: a statement the parser abandoned, a missing body, or what a <c>when</c> over a
    /// value of an unknown type does when no entry matches.
    /// </summary>
    public bool HasUnknownOutcome { get; } = hasUnknownOutcome;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
