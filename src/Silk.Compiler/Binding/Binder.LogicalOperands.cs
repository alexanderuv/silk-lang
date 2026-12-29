using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The errors of <c>a || b</c> and <c>a &amp;&amp; b</c> with an operand that may be null.
/// </summary>
internal sealed partial class Binder
{
    private static bool IsLogical(Expression syntax)
        => WithoutParentheses(syntax) is BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or };

    /// <summary>
    /// Adds a note to the first error after <paramref name="count"/> diagnostics, that of <paramref name="syntax"/>, a <c>||</c> or
    /// <c>&amp;&amp;</c>, at each operand to compare with <c>null</c>. There is none unless every operand is a <c>Bool</c> then, and
    /// <paramref name="use"/> says that the result is used as one, or is all that gives a variable or property its type.
    /// </summary>
    private void NoteNullTests(int count, BinaryExpression syntax, BoundExpression left, BoundExpression right, ExpressionUse use)
    {
        var isUsedAsBool = use.IsCondition || use.IsInitializer && !IsLogical(syntax.Left) && !IsLogical(syntax.Right);
        if (!isUsedAsBool || !IsOrBecomesBool(left) || !IsOrBecomesBool(right))
            return;

        ImmutableArray<DiagnosticNote> notes =
            [.. NotesOnNullTest(left, IsTestForNull(syntax, left, isLeft: true)), .. NotesOnNullTest(right, IsTestForNull(syntax, right, isLeft: false))];
        foreach (var note in notes)
            _diagnostics.AddNoteToErrorAfter(count, note);

        // One whose type is not known has been tested before.
        bool IsOrBecomesBool(BoundExpression operand)
            => IsUsedAsNullTest(operand) || _body.UnknownReads.Contains(operand) || AsEachType(AsIfSmartCast(operand)).Any(static typed => typed.Type.NonNullable == TypeSymbol.Bool);
    }

    /// <summary>
    /// Binds <paramref name="operand"/>, the right one of a <c>||</c> or <c>&amp;&amp;</c>, as if a test had proved that <paramref name="value"/>,
    /// which its left one, <paramref name="tested"/>, is bound to and which may be null, is not.
    /// </summary>
    private Trial<BoundExpression> BindWherePresent(Expression operand, Expression tested, BoundExpression value, ExpressionUse use, BindingContext context)
        => _body.Try(() => BindExpression(operand, WherePresent(tested, value, context), use));

    /// <summary>
    /// Gets the context after <paramref name="tested"/>, which is bound to <paramref name="value"/> in <paramref name="context"/> and may be
    /// null, as if a test had proved that it is not.
    /// </summary>
    private BindingContext WherePresent(Expression tested, BoundExpression value, BindingContext context)
    {
        tested = WithoutParentheses(tested);
        var end = EndsOf(tested, context).WhenPresent;
        if (FindTested(tested, tested, value, After(end, context)) is { } found)
            end = end with { SmartCasts = Proved(found, value.Type.NonNullable, isTested: false) };
        return After(end, context) with { AssumedPresent = tested };
    }

    /// <summary>
    /// Gets whether <paramref name="warning"/>, one in the right operand of <paramref name="syntax"/>, a <c>||</c> or <c>&amp;&amp;</c>, says that an
    /// operator or a test for null has no effect on the left one, or on what a safe call in that is used on. These may be null: no test rules
    /// that out yet, and the error that says so is only reported once those of the right one are corrected.
    /// </summary>
    private bool IsWarningAboutLeft(Diagnostic warning, BinaryExpression syntax)
    {
        return (warning.Descriptor == DiagnosticDescriptors.Binder.UnneededNullOperator || warning.Descriptor == DiagnosticDescriptors.Binder.NullComparisonAlwaysSame
                || warning.Descriptor == DiagnosticDescriptors.Binder.TypeTestAlwaysSame)
            && Contains(syntax.Right, part => part switch
            {
                // A comparison is reported as a whole, and any other operator, which follows its operand, alone.
                BinaryExpression comparison when comparison.Span == warning.Span => MayBeNull(comparison.Left) || MayBeNull(comparison.Right),
                Expression operand => operand.Span.End <= warning.Span.Start
                    && string.IsNullOrWhiteSpace(TextOf(TextSpan.FromBounds(operand.Span.End, warning.Span.Start))) && MayBeNull(operand),
                _ => false,
            });

        bool MayBeNull(Expression operand)
            => IsWrittenLike(operand, syntax.Left) || Contains(syntax.Left, part => PartsOfSafeCall(part) is var (target, _) && IsWrittenLike(operand, target));
    }
}
