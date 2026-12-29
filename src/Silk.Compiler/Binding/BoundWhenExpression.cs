using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>when</c>, as a statement or as an expression. The subject, if any, is
/// evaluated once, into <see cref="SubjectVariable"/>; then the entries are tried
/// in order, and the body of the first one whose condition holds runs. If none
/// holds, <see cref="Else"/> runs, if there is one.
/// </summary>
/// <remarks>
/// It runs as the <c>if</c>s of <see cref="ToConditionals"/>, which the lowerer replaces it with, so it never
/// reaches the emitter.
/// </remarks>
internal sealed class BoundWhenExpression(
    SyntaxNode syntax,
    BoundExpression? subject,
    VariableSymbol? subjectVariable,
    IReadOnlyList<BoundWhenEntry> entries,
    BoundExpression? @else,
    bool isExhaustive,
    TypeSymbol type) : BoundExpression
{
    private BoundExpression? _conditionals;

    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitWhenExpression(this);

    /// <summary>
    /// Gets the subject's value, or <see langword="null"/> for a <c>when</c> without a subject.
    /// </summary>
    public BoundExpression? Subject { get; } = subject;

    /// <summary>
    /// Gets the local that holds the subject's value, which the entries' conditions
    /// read, or <see langword="null"/> for a <c>when</c> without a subject.
    /// </summary>
    public VariableSymbol? SubjectVariable { get; } = subjectVariable;

    /// <summary>
    /// Gets the entries other than <c>else</c>, in source order.
    /// </summary>
    public IReadOnlyList<BoundWhenEntry> Entries { get; } = entries;

    /// <summary>
    /// Gets the body of the <c>else</c> entry, or <see langword="null"/> if there is none.
    /// </summary>
    public BoundExpression? Else { get; } = @else;

    /// <summary>
    /// Gets whether the entries cover every value of a <c>Bool</c> or <c>Bool?</c> subject without an
    /// <c>else</c>. Then the last entry matches whenever it is reached, so it acts as
    /// the <c>else</c> (see <see cref="ToConditionals"/>).
    /// </summary>
    public bool IsExhaustive { get; } = isExhaustive;

    /// <summary>
    /// Gets the type: <c>Unit</c> for a statement, the unification of the bodies'
    /// types for an expression.
    /// </summary>
    public override TypeSymbol Type { get; } = type;

    /// <summary>
    /// Gets what runs once the subject is in its local: <c>if c1 || c2 { a } else if c3 { b } else { e }</c>, where each <c>if</c> has
    /// the syntax of its entry. The last entry of an exhaustive <c>when</c> is the final <c>else</c>. Its conditions are evaluated
    /// before its body only if they are more than comparisons with literals. It is always the same object.
    /// </summary>
    public BoundExpression ToConditionals() => _conditionals ??= CreateConditionals();

    private BoundExpression CreateConditionals()
    {
        var chain = Else;
        var tested = Entries.Count;
        if (IsExhaustive)
        {
            var last = Entries[--tested];
            chain = last.Conditions.All(IsComparisonWithLiteral)
                ? last.Body
                : new BoundBlockExpression(last.Syntax, [new BoundExpressionStatement(last.Syntax, ConditionOf(last))], last.Body);
        }

        for (var i = tested - 1; i >= 0; i--)
            chain = new BoundIfExpression(Entries[i].Syntax, ConditionOf(Entries[i]), Entries[i].Body, chain, Type);

        return chain ?? new BoundBlockExpression(Syntax, [], value: null);

        static BoundExpression ConditionOf(BoundWhenEntry entry)
            => entry.Conditions.Aggregate((left, right) => OperatorTable.JoinConditions(entry.Syntax, BinaryOperatorKind.Or, left, right));

        static bool IsComparisonWithLiteral(BoundExpression condition)
            => condition is BoundBinaryExpression { Right: BoundLiteralExpression or BoundTypedConstantExpression };
    }
}
