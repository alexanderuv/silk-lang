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
    // For each '||' and '&&' with an error whose use is unclear, the operator that reports it, and the notes, each with the operator that
    // reports its error, or null if comparisons with null do not correct it.
    private readonly Dictionary<Expression, (TextSpan Error, ImmutableArray<(TextSpan Error, DiagnosticNote Note)>? Notes)> _unclearNullTests = [];

    private static bool IsLogical(Expression syntax)
        => WithoutParentheses(syntax) is BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or };

    /// <summary>
    /// Adds a note to the error of <paramref name="syntax"/>, a <c>||</c> or <c>&amp;&amp;</c> used as <paramref name="use"/> says, at each
    /// operand to compare with <c>null</c>, if every operand is a <c>Bool</c> then and a <c>Bool</c> fits the use. Where the use is unclear,
    /// the operator around this one, if there is one, adds the notes.
    /// </summary>
    private void NoteNullTests(BinaryExpression syntax, BoundExpression left, BoundExpression right, ExpressionUse use)
    {
        // An operator beside an operand with an error may report none itself.
        var error = _diagnostics.HasErrorsAfter(0, syntax.Operator.Span) ? syntax.Operator.Span
            : _unclearNullTests.TryGetValue(WithoutParentheses(syntax.Left), out var inLeft) ? inLeft.Error
            : _unclearNullTests.TryGetValue(WithoutParentheses(syntax.Right), out var inRight) ? inRight.Error
            : syntax.Operator.Span;
        var fits = use.ExpectedType is null || IsImplicitConversion(TypeSymbol.Bool, use.ExpectedType);
        ImmutableArray<(TextSpan Error, DiagnosticNote Note)>? notes =
            fits && NotesOn(syntax.Left, left) is { } onLeft && NotesOn(syntax.Right, right) is { } onRight ? [.. onLeft, .. onRight] : null;
        if (use.IsUnclear)
        {
            _unclearNullTests[syntax] = (error, notes);
            return;
        }

        foreach (var (at, note) in notes ?? [])
            _diagnostics.AddNoteToErrorAt(at, note);

        ImmutableArray<(TextSpan, DiagnosticNote)>? NotesOn(Expression operand, BoundExpression value)
            => _unclearNullTests.TryGetValue(WithoutParentheses(operand), out var known) ? known.Notes
                : IsOrBecomesBool(operand, value) ? [.. NotesOnNullTest(value, IsTestForNull(syntax, value, isLeft: operand == syntax.Left)).Select(note => (error, note))]
                : null;

        // One whose type is not known has been tested before. If it reads such a value and reports nothing, its operator says what it gives.
        bool IsOrBecomesBool(Expression operand, BoundExpression value)
            => value.Type == TypeSymbol.Error ? IsComparison(WithoutParentheses(operand)) && !_diagnostics.HasErrorsAfter(0, operand.Span)
                : IsUsedAsNullTest(value) || _unknownReads.Contains(value) || AsEachType(AsIfSmartCast(value)).Any(static typed => typed.Type.NonNullable == TypeSymbol.Bool);

        static bool IsComparison(Expression operand)
            => operand is BinaryExpression { Operator.Kind: var kind } && BinaryOperatorTable.ByKind[kind].Precedence is Precedence.Comparison or Precedence.Equality;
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
                _unclearNullTests.Remove(expression);
            }

            foreach (var child in part.Children)
                rest.Push(child);
        }
    }
}
