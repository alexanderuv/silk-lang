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
            => IsUsedAsNullTest(operand) || _unknownReads.Contains(operand) || AsEachType(AsIfSmartCast(operand)).Any(static typed => typed.Type.NonNullable == TypeSymbol.Bool);
    }

    /// <summary>
    /// Binds <paramref name="operand"/>, the right one of a <c>||</c> or <c>&amp;&amp;</c>, as if a test had proved that <paramref name="value"/>,
    /// which its left one, <paramref name="tested"/>, is bound to and which may be null, is not. Only its type, and whether the operand may have
    /// errors then, are meant to be used, and the operand is bound again after this, so nothing that is recorded about it is kept.
    /// </summary>
    private (BoundExpression Value, bool MayHaveErrors) BindWherePresent(Expression operand, Expression tested, BoundExpression value, ExpressionUse use, BindingContext context)
    {
        var (diagnostics, trials, reads) = (_diagnostics, _argumentTrials, _unknownReads.Count);
        HashSet<ValueSymbol> held = [.. _heldInferenceDiagnostics.Keys];
        (_diagnostics, _argumentTrials, _trialDepth) = (new DiagnosticBag(), [], _trialDepth + 1);
        var bound = BindExpression(operand, WherePresent(tested, value, context), use);
        // The errors of an argument are not among the diagnostics of a trial.
        var mayHaveErrors = _diagnostics.HasErrors || _argumentTrials.Values.Any(static trial => trial.Bound.Type == TypeSymbol.Error);
        (_diagnostics, _argumentTrials, _trialDepth) = (diagnostics, trials, _trialDepth - 1);
        _unknownReads.RemoveRange(reads, _unknownReads.Count - reads);
        ForgetBinding(operand);

        // The binding that is kept may not use what a type has been inferred for here.
        foreach (var symbol in _heldInferenceDiagnostics.Keys.Except(held).ToList())
            ReportHeldInferenceDiagnostics(symbol);
        return (bound, mayHaveErrors);
    }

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
        return After(end, context);
    }

    /// <summary>
    /// Gets whether <paramref name="warning"/>, one in the right operand of <paramref name="syntax"/>, a <c>||</c>, says that an operator or a
    /// test for null has no effect on the left one, or on what a safe call in that is used on. These may be null where the right one runs, so
    /// the warning is wrong.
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

    /// <summary>
    /// Removes what binding <paramref name="code"/> has recorded about its parts.
    /// </summary>
    private void ForgetBinding(SyntaxNode code)
    {
        Stack<SyntaxNode> rest = new([code]);
        while (rest.TryPop(out var part))
        {
            _ends.Remove(part);
            _valueEnds.Remove(part);
            _knownCalls.Remove(part);
            _conditionOutcomes.Remove(part);
            _testedArguments.Remove(part);
            _testedReads.Remove(part);
            _conditionals.Remove(part);
            if (part is Expression expression)
            {
                _mistakenNullTests.Remove(expression);
                _testsOfKnownValues.Remove(expression);
            }

            foreach (var child in part.Children)
                rest.Push(child);
        }
    }
}
