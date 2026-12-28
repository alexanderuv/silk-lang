using System.Collections.Immutable;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The concatenation of two or more strings, left to right, which the lowerer makes
/// from a string template or a chain of <c>String + value</c>. The binder never
/// produces it.
/// </summary>
/// <remarks>
/// Every operand is a <c>String</c>: the lowerer has already converted each value to
/// text, flattened nested concatenations into this one and dropped empty string literals.
/// </remarks>
internal sealed class BoundConcatenationExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// The largest number of strings <c>String.Concat</c> takes as separate arguments.
    /// </summary>
    private const int MaxArguments = 4;

    /// <summary>
    /// Creates the concatenation of <paramref name="operands"/>.
    /// </summary>
    /// <param name="syntax">
    /// The syntax of the expression the concatenation replaces: a template, a
    /// <c>String + value</c> chain or a compound <c>+=</c>.
    /// </param>
    /// <param name="operands">The strings to join, left to right; at least two.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="operands"/> is default, holds fewer than two operands, or holds one that is not a <c>String</c>.
    /// </exception>
    public BoundConcatenationExpression(SyntaxNode syntax, ImmutableArray<BoundExpression> operands)
    {
        if (operands.IsDefault || operands.Length < 2)
            throw new ArgumentException("A concatenation has at least two operands.", nameof(operands));
        if (operands.FirstOrDefault(static candidate => candidate.Type != TypeSymbol.String) is { } operand)
            throw new ArgumentException($"A concatenation operand is of type '{operand.Type.Name}', not 'String'.", nameof(operands));

        Syntax = syntax;
        Operands = operands;
    }

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitConcatenationExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitConcatenationExpression(this);

    /// <summary>
    /// Gets the strings to join, in the order they are evaluated and joined.
    /// </summary>
    public ImmutableArray<BoundExpression> Operands { get; }

    /// <summary>
    /// Gets whether there are so many operands that <c>String.Concat</c> takes an array of them, which is made before the first is
    /// evaluated.
    /// </summary>
    public bool NeedsArray => Operands.Length > MaxArguments;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.String;
}
