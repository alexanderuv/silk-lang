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
/// <param name="conditionals">The conditionals in the code, which the lowerer adds.</param>
internal sealed class BoundErrorExpression(
    SyntaxNode? syntax, BoundErrorKind kind = BoundErrorKind.Rejected, IReadOnlyList<BoundExpression>? conditionals = null) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <summary>
    /// Gets what the error stands for, which decides how a path goes on from it.
    /// </summary>
    public BoundErrorKind Kind { get; } = kind;

    /// <summary>
    /// Gets the conditionals in the code that the error stands for, in source order and without those inside another
    /// one, so that flow analysis can still follow their branches. There are none before lowering.
    /// </summary>
    public IReadOnlyList<BoundExpression> Conditionals { get; } = conditionals ?? [];

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
