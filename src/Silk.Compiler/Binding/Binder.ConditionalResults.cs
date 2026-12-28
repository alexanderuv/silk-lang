using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The values that a conditional or a <c>??</c> gives, which the notes of an error about it are for.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets the values that <paramref name="value"/> may give, in the order of the source: those of each branch of a conditional and of the
    /// right operand of a <c>??</c>, also of nested ones, or only itself if it is neither. A literal <c>null</c> is left out, because no
    /// operator or check makes it another value. The left operand of a <c>??</c> is too, because it is not null where it is the result.
    /// </summary>
    private IEnumerable<BoundExpression> ResultsOf(BoundExpression value) => WithoutConversion(value) switch
    {
        BoundTypedConstantExpression { Value: null } => [],
        BoundBlockExpression block => block.Value is { } last ? ResultsOf(last) : [],
        BoundNullCoalescingExpression coalesce => ResultsOf(coalesce.Right),
        BoundIfExpression or BoundWhenExpression => BranchesOf(value).SelectMany(ResultsOf),
        var operand when OperandOfText(operand) is { } right => ResultsOf(right),
        var result => [result],
    };

    /// <summary>
    /// Returns a value that stands for <paramref name="value"/> if each of its <see cref="ResultsOf"/> were what <paramref name="replace"/>
    /// gives for it, or <paramref name="value"/> itself if these have no common type. Only its type is meant to be used.
    /// </summary>
    private BoundExpression WithResults(BoundExpression value, Func<BoundExpression, BoundExpression> replace)
    {
        switch (WithoutConversion(value))
        {
            case BoundTypedConstantExpression { Value: null }:
                return value;
            case BoundBlockExpression block:
                return block.Value is { } last ? WithResults(last, replace) : value;
            case BoundNullCoalescingExpression or BoundIfExpression or BoundWhenExpression:
                List<SettledValue> results =
                [
                    .. BranchesOf(value)
                        .Where(branch => branch.Type != TypeSymbol.Error && WithoutConversion(branch) is not BoundTypedConstantExpression { Value: null })
                        .Select(branch => new SettledValue(WithResults(branch, replace))),
                ];
                return (CommonType(results) ?? CommonOtherType(results)) is { } type ? OfType(type) : value;
            case var operand when OperandOfText(operand) is { } right:
                return OfType(WithResults(right, replace).Type is NullableTypeSymbol ? MadeNullable(TypeSymbol.String) : TypeSymbol.String);
            case var result:
                return replace(result);
        }

        BoundVariableExpression OfType(TypeSymbol type) => new(value.Syntax!, new VariableSymbol("result", type));
    }

    /// <summary>
    /// Gets the branches of <paramref name="conditional"/>, or the operands of a <c>??</c>, the left one as the value that it is when it is
    /// not null.
    /// </summary>
    private IEnumerable<BoundExpression> BranchesOf(BoundExpression conditional) => WithoutConversion(conditional) switch
    {
        BoundIfExpression branches => branches.Else is { } @else ? [branches.Then, @else] : [branches.Then],
        BoundWhenExpression branches => branches.Entries.Select(static entry => entry.Body).Concat(branches.Else is { } @else ? [@else] : []),
        BoundNullCoalescingExpression coalesce => [coalesce.Value, coalesce.Right],
        _ => [],
    };

    /// <summary>
    /// Gets the right operand of a <c>??</c> that <paramref name="value"/> is the text of, or null if the operand is (rule 7.6.1), or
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
        return value is BoundVariableExpression { Variable: { IsCopyOfNullable: false } variable } && _subjects.TryGetValue(variable, out var subject)
            && subject is BoundIfExpression or BoundWhenExpression or BoundNullCoalescingExpression
                ? subject
                : value;
    }
}
