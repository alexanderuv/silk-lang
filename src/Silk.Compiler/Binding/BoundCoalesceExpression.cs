using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The string <see cref="Left"/>, or, if it is null, <see cref="Right"/>, which is evaluated only
/// then. Only the lowerer makes it, for a string that .NET code may have left null.
/// </summary>
internal sealed class BoundCoalesceExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// Creates the choice between <paramref name="left"/> and <paramref name="right"/>.
    /// </summary>
    /// <param name="syntax">The syntax of the expression that needs a string.</param>
    /// <param name="left">The string that may be null.</param>
    /// <param name="right">The string to use instead of null.</param>
    /// <exception cref="ArgumentException">An operand is not a <c>String</c>.</exception>
    public BoundCoalesceExpression(SyntaxNode syntax, BoundExpression left, BoundExpression right)
    {
        if (left.Type.NonNullable != TypeSymbol.String)
            throw new ArgumentException($"The operand is of type '{left.Type.Name}', not 'String'.", nameof(left));
        if (right.Type != TypeSymbol.String)
            throw new ArgumentException($"The operand is of type '{right.Type.Name}', not 'String'.", nameof(right));

        Syntax = syntax;
        Left = left;
        Right = right;
    }

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCoalesceExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitCoalesceExpression(this);

    /// <summary>
    /// Gets the string that may be null.
    /// </summary>
    public BoundExpression Left { get; }

    /// <summary>
    /// Gets the string to use instead of null.
    /// </summary>
    public BoundExpression Right { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.String;
}
