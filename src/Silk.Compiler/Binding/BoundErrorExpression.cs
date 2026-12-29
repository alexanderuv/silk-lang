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
internal sealed class BoundErrorExpression(SyntaxNode? syntax) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
