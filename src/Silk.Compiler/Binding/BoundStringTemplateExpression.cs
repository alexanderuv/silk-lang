using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A string template (<c>"Hi $name, ${expr}"</c>): the concatenation of its parts,
/// each converted to text with its type's value-to-string conversion.
/// </summary>
/// <remarks>
/// The lowerer rewrites it into <c>String + value</c> concatenations, so it never
/// reaches the emitter.
/// </remarks>
internal sealed class BoundStringTemplateExpression : BoundExpression
{
    public BoundStringTemplateExpression(SyntaxNode syntax, IReadOnlyList<BoundExpression> parts)
    {
        Syntax = syntax;
        Parts = parts;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitStringTemplateExpression(this);

    /// <summary>
    /// Gets the parts in order: string literals for the text between interpolations,
    /// and the interpolated expressions with their own types.
    /// </summary>
    public IReadOnlyList<BoundExpression> Parts { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.String;
}
