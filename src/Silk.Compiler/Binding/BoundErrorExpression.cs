using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents an error expression used for error recovery during binding.
/// </summary>
internal sealed class BoundErrorExpression : BoundExpression
{
    public BoundErrorExpression(SyntaxNode? syntax)
    {
        Syntax = syntax;
    }

    public override SyntaxNode? Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitErrorExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Error;
}
