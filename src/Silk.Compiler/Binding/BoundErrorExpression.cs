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
/// <param name="kind">What the error stands for.</param>
internal sealed class BoundErrorExpression(SyntaxNode? syntax, BoundErrorKind kind = BoundErrorKind.Rejected) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <summary>
    /// Gets what the error stands for, which decides how a path goes on from it.
    /// </summary>
    public BoundErrorKind Kind { get; } = kind;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
