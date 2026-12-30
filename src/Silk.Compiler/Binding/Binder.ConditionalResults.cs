using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>
/// The values that a conditional or a <c>??</c> gives, which the notes of an error about it are for.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets the values that <paramref name="value"/> may give, in the order of the source: those of each branch of a conditional and of the
    /// right operand of a <c>??</c>, also of nested ones, or only itself if it is neither. The left operand of a <c>??</c> is left out,
    /// because it is not null where it is the result.
    /// </summary>
    private IEnumerable<BoundExpression> ResultsOf(BoundExpression value) => WithoutConversion(value) switch
    {
        BoundBlockExpression block => block.Value is { } last ? ResultsOf(last) : [],
        BoundNullCoalescingExpression coalesce => ResultsOf(coalesce.Right),
        BoundIfExpression or BoundWhenExpression or BoundTryExpression => BranchesOf(value).SelectMany(ResultsOf),
        var operand when OperandOfText(operand) is { } right => ResultsOf(right),
        var result => [result],
    };

    /// <summary>
    /// Gets whether <paramref name="value"/> is a literal <c>null</c>, also one that has been converted to a nullable type, or a block or
    /// conditional that gives nothing else.
    /// </summary>
    private bool IsNull(BoundExpression value) => WithoutConversion(value) switch
    {
        BoundBlockExpression block => block.Value is { } last && IsNull(last),
        BoundIfExpression or BoundWhenExpression or BoundTryExpression => BranchesOf(value).All(IsNull),
        var result => result.Syntax is LiteralExpression { Kind: LiteralKind.Null },
    };

    /// <summary>
    /// Gets the branches of <paramref name="conditional"/>, or the operands of a <c>??</c>, the left one as the value that it is when it is
    /// not null.
    /// </summary>
    private IEnumerable<BoundExpression> BranchesOf(BoundExpression conditional) => WithoutConversion(conditional) switch
    {
        BoundIfExpression branches => branches.Else is { } @else ? [branches.Then, @else] : [branches.Then],
        BoundWhenExpression branches => branches.Entries.Select(static entry => entry.Body).Concat(branches.Else is { } @else ? [@else] : []),
        BoundTryExpression attempt => [attempt.Body, .. attempt.Catches.Select(static clause => clause.Body)],
        BoundNullCoalescingExpression coalesce => [coalesce.Value, coalesce.Right],
        _ => [],
    };

    /// <summary>
    /// Gets the right operand of a <c>??</c> that <paramref name="value"/> is the text of, or null if the operand is, or
    /// <see langword="null"/> if it is no such text.
    /// </summary>
    private static BoundExpression? OperandOfText(BoundExpression value)
        => value is BoundSafeCallExpression { Access: BoundStringTemplateExpression, Receiver: var operand } ? operand : null;

    /// <summary>
    /// Gets what <paramref name="value"/> was before it was converted implicitly, as to the type of the conditional that it is a branch of,
    /// and the conditional itself for the subject of a <c>when</c> that is one. A safe call on a value that is not null stays as it is.
    /// </summary>
    private BoundExpression WithoutConversion(BoundExpression value)
    {
        while (value is BoundConversionExpression { Operand: var operand } && operand.Syntax == value.Syntax && FindConvertedAccess(value) is null)
            value = operand;
        return value is BoundVariableExpression { Variable: { IsCopyOfNullable: false } variable }
            && _body.FindSubject(variable) is (BoundIfExpression or BoundWhenExpression or BoundTryExpression or BoundNullCoalescingExpression) and var subject
                ? subject
                : value;
    }
}
