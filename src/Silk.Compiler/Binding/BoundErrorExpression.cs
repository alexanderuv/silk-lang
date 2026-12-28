using System.Collections.ObjectModel;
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
/// <param name="conditionals">The conditionals in the code, which the lowerer adds, or <see langword="null"/> for none.</param>
internal sealed class BoundErrorExpression(
    SyntaxNode? syntax, BoundErrorKind kind = BoundErrorKind.Rejected, IReadOnlyDictionary<SyntaxNode, BoundExpression>? conditionals = null)
    : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <summary>
    /// Gets what the error stands for, which decides how a path goes on from it.
    /// </summary>
    public BoundErrorKind Kind { get; } = kind;

    /// <summary>
    /// Gets the read of a value that may be null, if the error stands for one that <see cref="SmartCasts.UnknownTests"/> may have tested. Only what
    /// is wrong with the value whether it is null or not is still reported.
    /// </summary>
    public BoundExpression? UntestedRead { get; init; }

    /// <summary>
    /// Gets the conditionals in the code that the error stands for by their syntax, without those inside another one,
    /// so that flow analysis can still follow their branches, and the receivers of safe calls (see
    /// <see cref="BoundProgram.Conditionals"/>). There are none before lowering.
    /// </summary>
    public IReadOnlyDictionary<SyntaxNode, BoundExpression> Conditionals { get; } = conditionals ?? ReadOnlyDictionary<SyntaxNode, BoundExpression>.Empty;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
