using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// A value whose type may not be settled yet. The branches of a conditional, or operands of a <c>??</c>, are bound before
/// the type they unify to is known, so the integer literals they end in stay flexible
/// until unification, or the expected type, settles that type (rule 5.9.2). Settling
/// builds the bound expression once, with each literal bound as the settled type; a
/// literal nothing settles keeps its own type, <c>Int</c> if it fits.
/// </summary>
internal abstract class FlexibleValue
{
    /// <summary>
    /// Gets the syntax the value was bound from, where a missing value is reported.
    /// </summary>
    public abstract SyntaxNode Syntax { get; }

    /// <summary>
    /// Gets the value's own type: the type it settles on when nothing else settles it.
    /// </summary>
    public abstract TypeSymbol Type { get; }
}

/// <summary>
/// A value whose type is settled: any bound expression but a conditional, <c>??</c> or block
/// whose branches are still flexible.
/// </summary>
internal sealed class SettledValue(BoundExpression expression) : FlexibleValue
{
    /// <summary>
    /// Gets the bound expression.
    /// </summary>
    public BoundExpression Expression { get; } = expression;

    /// <inheritdoc/>
    public override SyntaxNode Syntax => Expression.Syntax
        ?? throw new InvalidOperationException("A value bound from source has syntax.");

    /// <inheritdoc/>
    public override TypeSymbol Type => Expression.Type;
}

/// <summary>
/// A block, or a branch statement bound as one, whose value, if it has one, is its
/// trailing expression.
/// </summary>
internal sealed class FlexibleBlock(SyntaxNode syntax, IReadOnlyList<BoundStatement> statements, FlexibleValue? value) : FlexibleValue
{
    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; } = syntax;

    /// <summary>
    /// Gets the statements before the value, or all of them when the block has no value.
    /// </summary>
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;

    /// <summary>
    /// Gets the block's value, or <see langword="null"/> when it has none.
    /// </summary>
    public FlexibleValue? Value { get; } = value;

    /// <inheritdoc/>
    public override TypeSymbol Type => Value?.Type ?? TypeSymbol.Unit;
}

/// <summary>
/// An <c>if</c> or a ternary. Its <see cref="Type"/> is the unification of its branches
/// where its value is used, and <c>Unit</c> where it is discarded.
/// </summary>
internal sealed class FlexibleIf(SyntaxNode syntax, BoundExpression condition, FlexibleValue then, FlexibleValue? @else, TypeSymbol type)
    : FlexibleValue
{
    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; } = syntax;

    /// <summary>
    /// Gets the bound condition.
    /// </summary>
    public BoundExpression Condition { get; } = condition;

    /// <summary>
    /// Gets the branch taken when the condition holds.
    /// </summary>
    public FlexibleValue Then { get; } = then;

    /// <summary>
    /// Gets the other branch, or <see langword="null"/> for an <c>if</c> without <c>else</c>.
    /// </summary>
    public FlexibleValue? Else { get; } = @else;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}

/// <summary>
/// A <c>when</c>. Its <see cref="Type"/> is the unification of its bodies where its value
/// is used, and <c>Unit</c> where it is discarded.
/// </summary>
internal sealed class FlexibleWhen(
    WhenExpression syntax,
    BoundExpression? subject,
    VariableSymbol? subjectVariable,
    IReadOnlyList<FlexibleWhenEntry> entries,
    FlexibleValue? @else,
    bool isExhaustive,
    TypeSymbol type) : FlexibleValue
{
    /// <inheritdoc/>
    public override WhenExpression Syntax { get; } = syntax;

    /// <summary>
    /// Gets the subject's bound value, or <see langword="null"/> for a subjectless <c>when</c>.
    /// </summary>
    public BoundExpression? Subject { get; } = subject;

    /// <summary>
    /// Gets the local the subject is evaluated into, or <see langword="null"/> without a subject.
    /// </summary>
    public VariableSymbol? SubjectVariable { get; } = subjectVariable;

    /// <summary>
    /// Gets the entries other than <c>else</c>, in order.
    /// </summary>
    public IReadOnlyList<FlexibleWhenEntry> Entries { get; } = entries;

    /// <summary>
    /// Gets the body of the <c>else</c> entry, or <see langword="null"/> without one.
    /// </summary>
    public FlexibleValue? Else { get; } = @else;

    /// <summary>
    /// Gets whether the entries cover every value of the subject without <c>else</c>.
    /// </summary>
    public bool IsExhaustive { get; } = isExhaustive;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}

/// <summary>
/// A <c>try</c>. Its <see cref="Type"/> is the unification of its <c>try</c> and <c>catch</c> blocks where its value is used, and
/// <c>Unit</c> where it is discarded.
/// </summary>
internal sealed class FlexibleTry(TryExpression syntax, FlexibleValue body, IReadOnlyList<FlexibleCatch> catches, BoundExpression? @finally, TypeSymbol type)
    : FlexibleValue
{
    /// <inheritdoc/>
    public override TryExpression Syntax { get; } = syntax;

    /// <summary>
    /// Gets the <c>try</c> block.
    /// </summary>
    public FlexibleValue Body { get; } = body;

    /// <summary>
    /// Gets the <c>catch</c> blocks, in order.
    /// </summary>
    public IReadOnlyList<FlexibleCatch> Catches { get; } = catches;

    /// <summary>
    /// Gets the bound <c>finally</c> block, whose value is discarded, or <see langword="null"/> without one.
    /// </summary>
    public BoundExpression? Finally { get; } = @finally;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}

/// <summary>
/// A <c>??</c>. Its <see cref="Type"/> is the unification of its operands, the left one without its <c>?</c>, or that of
/// <see cref="Text"/> (rules 7.6 and 7.6.1).
/// </summary>
internal sealed class FlexibleCoalesce(BinaryExpression syntax, PresentValue left, FlexibleValue right, TypeSymbol type, TypeSymbol? text) : FlexibleValue
{
    /// <inheritdoc/>
    public override BinaryExpression Syntax { get; } = syntax;

    /// <summary>
    /// Gets the left operand, as the value that it is when it is not null.
    /// </summary>
    public PresentValue Left { get; } = left;

    /// <summary>
    /// Gets the right operand.
    /// </summary>
    public FlexibleValue Right { get; } = right;

    /// <summary>
    /// Gets <c>String</c>, or <c>String?</c> if <see cref="Right"/> may be null, where one operand is a string and the other
    /// becomes text, and otherwise <see langword="null"/>.
    /// </summary>
    public TypeSymbol? Text { get; } = text;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}

/// <summary>
/// The value of <see cref="Nullable"/>, the left operand of a <c>??</c>, where it is known not to be null.
/// </summary>
internal sealed class PresentValue(FlexibleValue nullable) : FlexibleValue
{
    /// <summary>
    /// Gets the operand, which may be null.
    /// </summary>
    public FlexibleValue Nullable { get; } = nullable;

    /// <inheritdoc/>
    public override SyntaxNode Syntax => Nullable.Syntax;

    /// <inheritdoc/>
    public override TypeSymbol Type => Nullable.Type.NonNullable;
}

/// <summary>
/// An entry of a <see cref="FlexibleWhen"/>: its bound conditions and its body.
/// </summary>
/// <param name="Syntax">The entry.</param>
/// <param name="Conditions">The bound conditions, in order.</param>
/// <param name="Body">The body.</param>
internal sealed record FlexibleWhenEntry(WhenEntry Syntax, IReadOnlyList<BoundExpression> Conditions, FlexibleValue Body);

/// <summary>
/// A <c>catch</c> of a <see cref="FlexibleTry"/>.
/// </summary>
/// <param name="Syntax">The <c>catch</c>.</param>
/// <param name="ExceptionType">The type of the exceptions that it handles.</param>
/// <param name="Variable">The local that holds the exception, or <see langword="null"/> for <c>catch { }</c>.</param>
/// <param name="Body">The block.</param>
internal sealed record FlexibleCatch(CatchClause Syntax, TypeSymbol ExceptionType, VariableSymbol? Variable, FlexibleValue Body);
