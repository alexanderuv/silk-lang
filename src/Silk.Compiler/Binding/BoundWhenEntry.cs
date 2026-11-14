using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// An entry of a <see cref="BoundWhenExpression"/> other than <c>else</c>: its
/// conditions, tested in order until one holds, and the body that runs if one does.
/// </summary>
internal sealed class BoundWhenEntry : BoundNode
{
    public BoundWhenEntry(SyntaxNode syntax, IReadOnlyList<BoundExpression> conditions, BoundExpression body)
    {
        Syntax = syntax;
        Conditions = conditions;
        Body = body;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitWhenEntry(this);

    /// <summary>
    /// Gets the conditions, each of type <c>Bool</c>. With a subject, each compares
    /// the subject's local with a value or a range.
    /// </summary>
    public IReadOnlyList<BoundExpression> Conditions { get; }

    /// <summary>
    /// Gets the body, already converted to the <c>when</c>'s type when it is used as a value.
    /// </summary>
    public BoundExpression Body { get; }
}
