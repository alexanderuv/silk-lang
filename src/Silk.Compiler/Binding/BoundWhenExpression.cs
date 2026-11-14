using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>when</c>, as a statement or as an expression. The subject, if any, is
/// evaluated once, into <see cref="SubjectVariable"/>; then the entries are tried
/// in order, and the body of the first one whose condition holds runs. If none
/// holds, <see cref="Else"/> runs, if there is one.
/// </summary>
/// <remarks>
/// The lowerer rewrites it into a chain of <see cref="BoundIfExpression"/>s, so it
/// never reaches the emitter.
/// </remarks>
internal sealed class BoundWhenExpression : BoundExpression
{
    public BoundWhenExpression(
        SyntaxNode syntax,
        BoundExpression? subject,
        VariableSymbol? subjectVariable,
        IReadOnlyList<BoundWhenEntry> entries,
        BoundExpression? @else,
        bool isExhaustive,
        TypeSymbol type)
    {
        Syntax = syntax;
        Subject = subject;
        SubjectVariable = subjectVariable;
        Entries = entries;
        Else = @else;
        IsExhaustive = isExhaustive;
        Type = type;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitWhenExpression(this);

    /// <summary>
    /// Gets the subject's value, or <see langword="null"/> for a <c>when</c> without a subject.
    /// </summary>
    public BoundExpression? Subject { get; }

    /// <summary>
    /// Gets the local that holds the subject's value, which the entries' conditions
    /// read, or <see langword="null"/> for a <c>when</c> without a subject.
    /// </summary>
    public VariableSymbol? SubjectVariable { get; }

    /// <summary>
    /// Gets the entries other than <c>else</c>, in source order.
    /// </summary>
    public IReadOnlyList<BoundWhenEntry> Entries { get; }

    /// <summary>
    /// Gets the body of the <c>else</c> entry, or <see langword="null"/> if there is none.
    /// </summary>
    public BoundExpression? Else { get; }

    /// <summary>
    /// Gets whether the entries cover every value of a <c>Bool</c> subject without an
    /// <c>else</c>. Then the last entry matches whenever it is reached, so it acts as
    /// the <c>else</c> and its conditions are not tested.
    /// </summary>
    public bool IsExhaustive { get; }

    /// <summary>
    /// Gets the type: <c>Unit</c> for a statement, the unification of the bodies'
    /// types for an expression.
    /// </summary>
    public override TypeSymbol Type { get; }
}
