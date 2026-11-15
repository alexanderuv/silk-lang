using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A string template (<c>"Hi $name, ${expr}"</c>): the concatenation of its parts,
/// each converted to text with its type's value-to-string conversion.
/// </summary>
/// <remarks>
/// The lowerer rewrites it into a <see cref="BoundConcatenationExpression"/>, or, when
/// at most one part remains, into that part's text or the empty string, so it never
/// reaches the emitter.
/// </remarks>
internal sealed class BoundStringTemplateExpression(SyntaxNode syntax, IReadOnlyList<BoundExpression> parts) : BoundExpression
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitStringTemplateExpression(this);

    /// <summary>
    /// Gets the parts in order: string literals for the text between interpolations,
    /// and the interpolated expressions with their own types.
    /// </summary>
    public IReadOnlyList<BoundExpression> Parts { get; } = parts;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.String;
}
