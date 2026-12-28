using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// What an error says about <c>a || b</c> and <c>a &amp;&amp; b</c> with an operand that may be null, which are written as in JavaScript.
/// </summary>
internal sealed partial class Binder
{
    // The operands of each '||', without parentheses, with those of the ones that are operands themselves in their place.
    private readonly Dictionary<BinaryExpression, ImmutableArray<(Expression Syntax, TypeSymbol Type)>> _operandsOfOrs = [];

    private static bool IsLogical(Expression syntax)
        => WithoutParentheses(syntax) is BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or };

    /// <summary>
    /// Gets the notes for the error of <paramref name="syntax"/>, a <c>||</c> or <c>&amp;&amp;</c> used as <paramref name="use"/> says, that
    /// lead to a program that works. A comparison with <c>null</c> does if both operands are a <c>Bool</c> then. Otherwise, or where the
    /// value of one of two operands that may be null is meant, a <c>??</c>, a <c>?.</c> or a conditional may do what is meant.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnLogicalOperands(BinaryExpression syntax, BoundExpression left, BoundExpression right, ExpressionUse use)
    {
        if (use.IsUnclear || left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error || left.Type == TypeSymbol.Null || right.Type == TypeSymbol.Null
            || IsDefinedWithoutNull(syntax, syntax.Operator.Kind, left, right))
        {
            return [];
        }

        var expected = use.ExpectedType is { HasValue: true } type ? type : null;
        ImmutableArray<DiagnosticNote> comparisons = (expected is null || IsImplicitConversion(TypeSymbol.Bool, expected)) && IsOrBecomesBool(left) && IsOrBecomesBool(right)
            ? [.. NotesOnNullTest(left, IsTestForNull(syntax, left, isLeft: true)), .. NotesOnNullTest(right, IsTestForNull(syntax, right, isLeft: false))]
            : [];
        if (left.Type is not NullableTypeSymbol || !comparisons.IsEmpty && (use.IsCondition || right.Type is not NullableTypeSymbol))
            return comparisons;

        return (syntax.Operator.Kind == BinaryOperatorKind.Or ? NoteOnDefault(syntax, left, right, use)
            : NoteOnSafeUse(syntax, right, use) ?? (comparisons.IsEmpty ? NoteOnUseWherePresent(syntax, left, right, use) : null)) is { } note ? [note] : comparisons;

        // One whose type is not known has been tested before.
        bool IsOrBecomesBool(BoundExpression operand)
            => IsUsedAsNullTest(operand) || _unknownReads.Contains(operand) || AsEachType(AsIfSmartCast(operand)).Any(static typed => typed.Type.NonNullable == TypeSymbol.Bool);
    }

    /// <summary>
    /// Gets the note that <paramref name="syntax"/>, an <c>a || b</c>, is written <c>a ?? b</c>, or <see langword="null"/> if that would
    /// have an error too. A right operand that uses the left one is no default value for it.
    /// </summary>
    private DiagnosticNote? NoteOnDefault(BinaryExpression syntax, BoundExpression left, BoundExpression right, ExpressionUse use)
    {
        var (present, other) = (new PresentValue(new SettledValue(left)), new SettledValue(right));
        if (use.IsCondition || !right.Type.HasValue || Uses(syntax.Right, syntax.Left) || !CanCoalesce())
            return null;

        var example = IsShortName(syntax.Left) && !IsOnSeveralLines(syntax) ? $", as in '{TextOf(syntax.Left)} ?? {TextOf(syntax.Right)}'" : "";
        return new(WithoutParentheses(syntax.Left).Span, $"use '??' for a default value{example}");

        bool CanCoalesce()
            => use.AllowsMixedBranches || FindTextType(present, other, use) is not null
                || (use.ExpectedType is { HasValue: true } expected
                    ? CanSettle(present, MadeNullable(expected)) && CanSettle(other, MadeNullable(expected))
                    : (CommonType([present, other]) ?? CommonOtherType([present, other])) is not null);
    }

    /// <summary>
    /// Gets the note that <paramref name="syntax"/>, a chain such as <c>a || b || "x"</c>, is written with <c>??</c>, or
    /// <see langword="null"/> if it is no chain of strings of which only the last one may never be null.
    /// </summary>
    private DiagnosticNote? NoteOnDefaults(BinaryExpression syntax, BoundExpression left, BoundExpression right, ExpressionUse use)
    {
        ImmutableArray<(Expression Syntax, TypeSymbol Type)> operands = [.. OperandsOf(syntax.Left, left), .. OperandsOf(syntax.Right, right)];
        _operandsOfOrs[syntax] = operands;
        if (operands.Length == 2 || use.IsUnclear || use.IsCondition
            || operands.Any(static operand => operand.Type.NonNullable != TypeSymbol.String)
            || operands[..^1].Any(static operand => operand.Type is not NullableTypeSymbol)
            || operands.Index().Any(later => operands[..later.Index].Any(earlier => Uses(later.Item.Syntax, earlier.Syntax)))
            || use.ExpectedType is { HasValue: true } expected && !IsImplicitConversion(operands[^1].Type, expected))
        {
            return null;
        }

        var example = IsShortName(operands[0].Syntax) && !IsOnSeveralLines(syntax) ? $", as in '{WithCoalescing(syntax)}'" : "";
        return new(operands[0].Syntax.Span, $"use '??' for a default value{example}");

        ImmutableArray<(Expression, TypeSymbol)> OperandsOf(Expression operand, BoundExpression value)
            => WithoutParentheses(operand) is var inner && inner is BinaryExpression or && _operandsOfOrs.TryGetValue(or, out var known) ? known : [(inner, value.Type)];

        string WithCoalescing(Expression part) => part switch
        {
            ParenthesizedExpression { Expression: var inner } when IsLogical(inner) => $"({WithCoalescing(inner)})",
            BinaryExpression { Operator.Kind: BinaryOperatorKind.Or } or => $"{WithCoalescing(or.Left)} ?? {WithCoalescing(or.Right)}",
            _ => TextOf(part),
        };
    }

    /// <summary>
    /// Gets the note that <paramref name="syntax"/>, an <c>a &amp;&amp; F(a)</c>, is written as an <c>if</c> where its value is not used, and
    /// as a conditional where it is, or <see langword="null"/> if that would have an error too. Only a right operand that uses the left one
    /// is known to be meant as the value.
    /// </summary>
    private DiagnosticNote? NoteOnUseWherePresent(BinaryExpression syntax, BoundExpression left, BoundExpression right, ExpressionUse use)
    {
        if (!IsUsedAsNullTest(left) || !IsShortName(syntax.Left) || IsOnSeveralLines(syntax))
            return null;

        var (tested, used) = (WithoutParentheses(syntax.Left), WithoutParentheses(syntax.Right));
        var isValue = !use.IsCondition && OperatorAround(syntax) is null && right.Type.HasValue && Uses(used, tested) && !IsWrittenLike(used, tested)
            && (use.ExpectedType is null || use.ExpectedType is NullableTypeSymbol expected && CanConvert(right, expected));
        return !use.IsValueUsed ? new(syntax.Span, $"write 'if {TextOf(tested)} != null {{ ... }}' instead")
            : isValue ? new(syntax.Span, $"write '{TextOf(tested)} != null ? {TextOf(syntax.Right)} : null' instead")
            : null;
    }

    /// <summary>
    /// Gets the note that <paramref name="syntax"/>, an <c>a &amp;&amp; a.b</c>, is written <c>a?.b</c>, or <see langword="null"/> if its
    /// right operand, <paramref name="right"/>, is not only a member, call or element of the left one, or does not fit where it is used.
    /// </summary>
    private DiagnosticNote? NoteOnSafeUse(BinaryExpression syntax, BoundExpression right, ExpressionUse use)
    {
        var fits = right.Type.HasValue ? use.ExpectedType is not { HasValue: true } expected || CanConvert(right, MadeNullable(expected)) : !use.IsValueUsed;
        if (!fits || FindSafeUse(syntax.Right) is not var (text, @operator))
            return null;

        var example = IsShortName(syntax.Left) && !IsOnSeveralLines(syntax) ? $", as in '{text}'" : "";
        return new(WithoutParentheses(syntax.Left).Span, $"use '{@operator}' to use it only when it is not null{example}");

        // Gets how a member or element of the left operand is written with a '?' after each value on the way, and the first operator then.
        // The left one may still be null in the arguments of a safe call.
        (string Text, string Operator)? FindSafeUse(Expression part)
        {
            part = WithoutParentheses(part);
            (Expression? Target, string Operator, int Start, SeparatedList<Argument>? Arguments) found = part switch
            {
                CallExpression { Callee: MemberAccessExpression callee } call => (callee.Target, "?.", callee.MemberName.Span.Start, call.Arguments),
                MemberAccessExpression member => (member.Target, "?.", member.MemberName.Span.Start, null),
                IndexExpression { Arguments: [var first, ..] } index => (index.Target, "?[", first.Span.Start, index.Arguments),
                _ => (null, "", 0, null),
            };
            var (target, @operator, start, arguments) = found;
            if (target is null || arguments?.Any(argument => Uses(argument, syntax.Left)) == true)
                return null;

            var rest = @operator + TextOf(TextSpan.FromBounds(start, part.Span.End));
            return IsWrittenLike(target, syntax.Left) ? (TextOf(target) + rest, @operator)
                : FindSafeUse(target) is var (before, firstOperator) ? (before + rest, firstOperator)
                : null;
        }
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
                _mistakenNullTests.Remove(expression);
            foreach (var child in part.Children)
                rest.Push(child);
        }
    }
}
