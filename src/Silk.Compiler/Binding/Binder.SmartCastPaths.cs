using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// The paths through a body, as far as smart casts need them (rule 7.12.1): what is proved after a statement, where only the
/// paths that do not leave it with a jump arrive.
/// </summary>
internal sealed partial class Binder
{
    // How the code bound so far ends, for each jump, conditional, block and loop, and for each expression that has an error or
    // proves something. Any other expression proves nothing.
    private readonly Dictionary<SyntaxNode, PathEnd> _ends = [];

    // How the code ends for each value of an expression bound so far, if that makes a difference: other code has run where it is
    // null than where it is not.
    private readonly Dictionary<SyntaxNode, ValueEnds> _valueEnds = [];

    // The calls that prove nothing else than what is recorded: those bound without an error, and those with one of a function
    // that only the program can declare or that never proves anything.
    private readonly HashSet<SyntaxNode> _knownCalls = [];

    // The jumps out of, and to the condition of, each loop bound so far.
    private readonly Dictionary<LoopTarget, LoopJumps> _loopJumps = [];

    /// <summary>
    /// Gets the context of code that runs after <paramref name="syntax"/>, bound in <paramref name="context"/>.
    /// </summary>
    private BindingContext After(SyntaxNode syntax, BindingContext context) => After(EndOf(syntax, context), context);

    /// <summary>
    /// Gets the context of code that runs after code in <paramref name="context"/> that ends in <paramref name="end"/>. Code
    /// after a jump never runs, and is bound as if it did.
    /// </summary>
    private static BindingContext After(PathEnd end, BindingContext context)
        => end.Kind == PathEndKind.Leaves ? context with { SmartCasts = end.SmartCasts, ExitsBefore = context.ExitsBefore + 1 }
            : end.SmartCasts == context.SmartCasts ? context
            : context with { SmartCasts = end.SmartCasts };

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends.
    /// </summary>
    private PathEnd EndOf(SyntaxNode syntax, BindingContext context)
        => _ends.TryGetValue(syntax, out var known) ? known
            : syntax is Argument argument ? EndOf(argument.Expression, context)
            : syntax is InterpolatedStringInterpolation interpolation ? EndOf(interpolation.Expression, context)
            : syntax is ErrorExpression error ? EndOfSkipped(error, context)
            : syntax is Expression or TypeSyntax or DeclarationStatement ? new(context.SmartCasts, PathEndKind.Continues)
            : EndOfParts(syntax, context);

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends: as its parts do that always run, one
    /// after the other.
    /// </summary>
    private PathEnd EndOfParts(SyntaxNode syntax, BindingContext context)
    {
        switch (syntax)
        {
            // The right operand runs for one result of the left one, also if it is a jump, which is an error.
            case BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or } logical:
                var isAnd = logical.Operator.Kind == BinaryOperatorKind.And;
                var left = EndOf(logical.Left, context);
                var beforeRight = After(logical.Left, isAnd, context);
                var right = EndOf(logical.Right, beforeRight);
                if (right.Kind == PathEndKind.Continues && right.SmartCasts == beforeRight.SmartCasts)
                    return left;

                return WithoutTestsIn([logical.Left], context, Join(
                    left with { SmartCasts = After(logical.Left, !isAnd, context).SmartCasts },
                    right with { Kind = Last(left.Kind, right.Kind) }));
            case UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var asserted }:
                return EndsOf(asserted, context).WhenPresent;
            case AsExpression { IsSafe: false, Expression: var cast, Type: var type } when !TakesNull(type):
                return EndsOf(cast, context).WhenPresent;
            case var _ when EndsOfSafeCall(syntax, context) is { } ends:
                return ends.End;
            default:
                return EndOfAll(syntax.Children, new(context.SmartCasts, PathEndKind.Continues), context);
        }
    }

    /// <summary>
    /// Gets how <paramref name="parts"/>, bound in <paramref name="context"/> or in one after it, end that run one after the
    /// other, after code that ends in <paramref name="end"/>.
    /// </summary>
    private PathEnd EndOfAll(IEnumerable<SyntaxNode> parts, PathEnd end, BindingContext context)
    {
        foreach (var part in parts)
            end = Then(end, EndOf(part, context), context);
        return end;
    }

    /// <summary>
    /// Gets how two parts end, bound in <paramref name="context"/> or in one after it, of which the one that ends in
    /// <paramref name="next"/> runs after the one that ends in <paramref name="end"/>.
    /// </summary>
    private static PathEnd Then(PathEnd end, PathEnd next, BindingContext context)
    {
        // A part that was bound after the others has kept what they prove.
        var smartCasts = next.Before == end.SmartCasts ? next.SmartCasts : Both(end.SmartCasts, next.SmartCasts, context.SmartCasts);
        return new(smartCasts, Last(end.Kind, next.Kind));
    }

    /// <summary>
    /// Gets what <see cref="Then"/> does for <paramref name="end"/>, one of those of the left operand, and the right operand
    /// <paramref name="code"/>, which ends in <paramref name="next"/> and was bound after all of them: tests of what it changes say nothing.
    /// </summary>
    private PathEnd ThenOperand(PathEnd end, SyntaxNode code, PathEnd next, BindingContext context)
        => Then(end with { SmartCasts = WithoutTestsOfChangedIn(code, end.SmartCasts, onlyUnbound: false) }, next, context);

    /// <summary>
    /// Gets how <paramref name="syntax"/>, an operator with an error bound in <paramref name="context"/>, ends. Hardly any but an
    /// equality takes null, so what may be null is meant to be tested first.
    /// </summary>
    private PathEnd EndOfRejected(BinaryExpression syntax, BindingContext context)
        => IsEquality(syntax.Operator.Kind) || syntax.Operator.Kind is BinaryOperatorKind.And or BinaryOperatorKind.Or ? EndOfParts(syntax, context)
            : ThenOperand(EndsOf(syntax.Left, context).WhenPresent, syntax.Right, EndsOf(syntax.Right, After(syntax.Left, context)).WhenPresent, context);

    /// <summary>
    /// Gets how <paramref name="syntax"/>, an expression or a branch bound in <paramref name="context"/>, ends for each value that it
    /// may have.
    /// </summary>
    private ValueEnds EndsOf(SyntaxNode syntax, BindingContext context)
    {
        if (syntax is Expression expression)
            syntax = WithoutParentheses(expression);
        if (_valueEnds.TryGetValue(syntax, out var known))
            return known;

        var end = EndOf(syntax, context);
        return syntax is LiteralExpression { Kind: LiteralKind.Null } ? new(end, end, end with { Kind = PathEndKind.Leaves }) : ValueEnds.Same(end);
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends if it is a safe call or an assignment to one, or
    /// returns <see langword="null"/>. Where its value is not null, the receiver is not null either, and the arguments have run (rule 6.7.1).
    /// </summary>
    private ValueEnds? EndsOfSafeCall(SyntaxNode syntax, BindingContext context)
    {
        if (PartsOfSafeCall(syntax) is not var (receiver, skippable))
            return null;

        var (_, skipped, present) = EndsOf(receiver, context);
        var ran = EndOfAll(skippable, present, context);
        if (syntax is CallExpression)
            ran = EndOfCall(syntax, ran, context);

        // The member may give null too.
        var end = Join(skipped, ran);
        return new(end, end, ran);
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends if it is an <c>as</c> whose result may be null, or
    /// returns <see langword="null"/>. Where it is not null, the value that is cast is not null either.
    /// </summary>
    private ValueEnds? EndsOfSafeCast(Expression syntax, BindingContext context)
        => syntax is AsExpression { Expression: var cast, IsSafe: var isSafe, Type: var type } && (isSafe || TakesNull(type))
            && EndsOf(cast, context) is { Differ: true } ends
                ? ends with { WhenNull = ends.End }
                : null;

    /// <summary>
    /// Gets how the parts of <paramref name="syntax"/>, a test of <paramref name="value"/> bound in <paramref name="context"/>, end for
    /// each value of that, which <paramref name="tested"/> is bound to unless it is the subject of a <c>when</c>.
    /// </summary>
    private ValueEnds EndsOfTested(SyntaxNode syntax, Expression? tested, BoundExpression value, BindingContext context)
    {
        if (tested is not null)
            return EndsOf(tested, context);

        var end = EndOfParts(syntax, context);
        if (!_valueEnds.TryGetValue(WithoutParentheses((Expression)value.Syntax!), out var subject))
            return ValueEnds.Same(end);

        // The conditions before this one have run since the subject was evaluated.
        return new(end, With(subject.WhenNull), With(subject.WhenPresent));

        PathEnd With(PathEnd ofSubject) => end with { SmartCasts = Both(end.SmartCasts, ofSubject.SmartCasts, subject.End.SmartCasts) };
    }

    /// <summary>
    /// Gets the context of code that runs only where <paramref name="syntax"/>, bound in <paramref name="context"/>, is not null.
    /// </summary>
    private BindingContext AfterPresent(Expression syntax, BindingContext context) => After(EndsOf(syntax, context).WhenPresent, context);

    /// <summary>
    /// Records that the path on which <paramref name="target"/>, the receiver of a safe call bound in <paramref name="context"/>, is null
    /// is one of <paramref name="kind"/>: it leaves if the receiver is never null, because the call then always runs (rule 6.7.1).
    /// </summary>
    private void RecordReceiver(Expression target, PathEndKind kind, BindingContext context)
    {
        var ends = EndsOf(target, context);
        _valueEnds[WithoutParentheses(target)] = ends with { WhenNull = ends.WhenNull with { Kind = kind } };
    }

    /// <summary>
    /// Gets the context of the value that is assigned to <paramref name="target"/>, bound in <paramref name="context"/>. In a
    /// safe call, it is evaluated only after all parts of the target.
    /// </summary>
    private BindingContext AfterTarget(Expression target, BindingContext context)
        => PartsOfSafeCall(target) is var (receiver, arguments)
            ? After(EndOfAll(arguments, EndsOf(receiver, context).WhenPresent, context), context)
            : After(target, context);

    /// <summary>
    /// Records that <paramref name="syntax"/>, bound in <paramref name="context"/>, ends in <paramref name="end"/>.
    /// </summary>
    private void RecordEnd(SyntaxNode syntax, PathEnd end, BindingContext context) => _ends[syntax] = end with { Before = context.SmartCasts };

    /// <summary>
    /// Records that <paramref name="syntax"/>, bound in <paramref name="context"/>, ends in <paramref name="ends"/>. If it is never null,
    /// the code for null never runs, and everything that it proves holds there too.
    /// </summary>
    private void RecordEnds(SyntaxNode syntax, ValueEnds ends, BindingContext context)
    {
        if (ends.Differ && ends.WhenNull.Kind == PathEndKind.Leaves)
            ends = ends with { WhenNull = ends.WhenNull with { SmartCasts = Both(ends.WhenNull.SmartCasts, ends.End.SmartCasts, SmartCasts.None) } };
        RecordEnd(syntax, ends.End, context);
        if (ends.Differ)
            _valueEnds[syntax] = ends.Select(end => end with { Before = context.SmartCasts });
        else
            _valueEnds.Remove(syntax);
    }

    /// <summary>
    /// Records how <paramref name="syntax"/>, bound in <paramref name="context"/> as a value of <paramref name="type"/>, ends,
    /// unless it is a conditional, a block or a <c>??</c>, which record that themselves. This is done for each expression as
    /// it is bound, so that the parts of its parts are not looked at again.
    /// </summary>
    private void RecordEnd(Expression syntax, TypeSymbol type, BindingContext context)
    {
        switch (syntax)
        {
            case IfExpression or TernaryExpression or WhenExpression or BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing }:
                return;
            case ReturnExpression or BreakExpression or ContinueExpression or ThrowExpression:
                RecordEnd(syntax, EndOfParts(syntax, context) with { Kind = PathEndKind.Leaves }, context);
                return;
            // One that is bound has recorded how its blocks end.
            case TryExpression when type != TypeSymbol.Error:
                return;
        }

        ForgetUnknownEnd(syntax, context);

        // An assertion proves the same whatever it is, and what a condition proves depends on its result.
        var isAssertion = syntax is UnaryExpression { Kind: UnaryOperatorKind.NotNull } or AsExpression;
        var ends = EndsOfSafeCall(syntax, context) ?? EndsOfSafeCast(syntax, context)
            ?? ValueEnds.Same(type == TypeSymbol.Error && syntax is BinaryExpression binary ? EndOfRejected(binary, context) : EndOfParts(syntax, context));
        if (isAssertion && _conditionOutcomes.TryGetValue(syntax, out var proved))
        {
            var before = ends.End.SmartCasts;
            ends = ends.Select(end => end with { SmartCasts = Both(end.SmartCasts, proved.WhenTrue, before) });
        }

        if (syntax is CallExpression)
        {
            if (PartsOfSafeCall(syntax) is null)
                ends = ValueEnds.Same(EndOfCall(syntax, ends.End, context));
            if (type == TypeSymbol.Nothing)
                ends = ends.After(PathEndKind.Leaves);
            if (type != TypeSymbol.Error)
                _knownCalls.Add(syntax);
        }

        if (type == TypeSymbol.Error)
        {
            var names = NamesTestedIn(syntax, onlyAssertions: syntax is not TryExpression, context).ToList();
            ends = ends.Select(end => end with { SmartCasts = WithoutTestsOfChangedIn(syntax, end.SmartCasts.WithUnknown(names)) });
            if (syntax is CallExpression failed && MayMeanDotNetCall(failed, context))
                ends = ends.Select(end => end with { SmartCasts = WithUnknownProofs(failed.Arguments, end.SmartCasts, context) });

            // It may call a function that never returns. The code in a 'try' that is not supported yet is not bound. In a trial, a member
            // of the expected type is an error only because that type is not known.
            if (syntax is TryExpression || syntax is CallExpression call && !(_trialDepth > 0 && call.Callee is ImplicitMemberExpression))
                ends = MayLeave(syntax, ends, context);
        }

        if (syntax is UnaryExpression increment && IsIncrement(increment))
            ends = ends.Select(end => end with { SmartCasts = WithoutTestsOfChanged(increment.Operand, end.SmartCasts) });
        if (isAssertion || type == TypeSymbol.Error || ends.Differ || ends.End.Kind != PathEndKind.Continues || ends.End.SmartCasts != context.SmartCasts)
            RecordEnds(syntax, ends, context);
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, a branch of a conditional or the right operand of a <c>??</c> that is bound in
    /// <paramref name="context"/> to <paramref name="value"/>, ends for each value. One with an error, such as <c>retrun</c>, may have been
    /// meant to leave, but not a member of the expected type, which has none yet while an overload is tried.
    /// </summary>
    private ValueEnds EndsOfBranch(SyntaxNode syntax, FlexibleValue value, BindingContext context)
    {
        while (value is FlexibleBlock { Value: { } inner })
            value = inner;

        // A conditional in it has recorded how its own branches end. A 'when' entry without braces may be a block without a value.
        var ends = EndsOf(syntax, context);
        var isUnknown = value is SettledValue && value.Type == TypeSymbol.Error && ImplicitMemberOf(value) is null
            || syntax is Expression && value is FlexibleBlock { Statements: [BoundExpressionStatement { Expression: BoundErrorExpression }] };
        return isUnknown ? MayLeave(syntax, ends, context) : ends;
    }

    /// <summary>
    /// Records how <paramref name="range"/>, whose bounds are bound in <paramref name="context"/>, ends, also for
    /// <paramref name="written"/>, which may have parentheses around it.
    /// </summary>
    private void RecordRange(Expression written, RangeExpression range, BindingContext context)
    {
        var end = EndOfParts(range, context);
        RecordEnd(range, end, context);
        RecordEnd(written, end, context);
    }

    /// <summary>
    /// Records that it is not known how <paramref name="syntax"/> in <paramref name="context"/> ends, because
    /// <paramref name="reported"/>, which is all that it consists of, has been reported: it may have been meant to leave.
    /// </summary>
    private void RecordUnknownEnd(Statement syntax, Expression reported, BindingContext context)
        => RecordEnd(syntax, MayLeave(syntax, EndOf(reported, context), context), context);

    /// <summary>
    /// Returns <paramref name="end"/>, that of <paramref name="syntax"/> in <paramref name="context"/>, as one of which it is not
    /// known whether it leaves, by a jump out of the loop around it for example.
    /// </summary>
    private PathEnd MayLeave(SyntaxNode syntax, PathEnd end, BindingContext context)
    {
        if (!context.Loops.IsEmpty)
            RecordJump(syntax, context.Loops.Peek(), static jumps => jumps.Unknown, PathEndKind.Unknown, context with { SmartCasts = end.SmartCasts });
        return end with { Kind = Last(end.Kind, PathEndKind.Unknown) };
    }

    /// <summary>
    /// Returns <paramref name="ends"/>, those of <paramref name="syntax"/> in <paramref name="context"/>, as <see cref="MayLeave(SyntaxNode, PathEnd, BindingContext)"/> does.
    /// </summary>
    private ValueEnds MayLeave(SyntaxNode syntax, ValueEnds ends, BindingContext context)
    {
        _ = MayLeave(syntax, ends.End, context);
        return ends.After(PathEndKind.Unknown);
    }

    /// <summary>
    /// Removes what is recorded about the end of <paramref name="syntax"/> in <paramref name="context"/>: it may have had an error only
    /// in a trial binding, where less is known.
    /// </summary>
    private void ForgetUnknownEnd(SyntaxNode syntax, BindingContext context)
    {
        _ends.Remove(syntax);
        _valueEnds.Remove(syntax);
        if (!context.Loops.IsEmpty)
            _loopJumps[context.Loops.Peek()].Unknown.Remove(syntax);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, a <c>??</c> in <paramref name="context"/>, proves: its <paramref name="left"/> value
    /// is not null after it if the <paramref name="right"/> one leaves (rule 7.12.1).
    /// </summary>
    private void RecordCoalesce(BinaryExpression syntax, FlexibleValue left, FlexibleValue right, BindingContext context)
    {
        _conditionOutcomes.Remove(syntax);
        var ofLeft = EndsOf(syntax.Left, context);
        var afterLeft = After(ofLeft.WhenNull, context);
        var other = EndsOfBranch(syntax.Right, right, afterLeft).After(ofLeft.WhenNull.Kind);

        // Without a jump or a proof on the right, nothing is shared that did not hold before.
        if (!ofLeft.Differ && other.End.Kind == PathEndKind.Continues && other.End.SmartCasts == afterLeft.SmartCasts)
        {
            RecordEnds(syntax, ValueEnds.Same(other.End), context);
            return;
        }

        var present = ofLeft.WhenPresent;
        var mayLeave = other.End.Kind == PathEndKind.Leaves || !HasOnlyErrorsAboutNull(syntax.Right, []);
        if (left.Type == TypeSymbol.Error && mayLeave && TestsMissingName(syntax.Left, context))
            present = WithUnknownTest(present, syntax.Left);
        if (left is SettledValue { Expression: { Type: NullableTypeSymbol } value } && FindTested(syntax, syntax.Left, value, After(present, context)) is { } tested)
            present = present with { SmartCasts = Proved(tested, value.Type.NonNullable, isTested: false) };
        RecordEnds(syntax, new(Join(present, other.End), other.WhenNull, Join(present, other.WhenPresent)), context);

        // As a condition, it has the result of the right operand only where the left one is null.
        if (_conditionOutcomes.TryGetValue(WithoutParentheses(syntax.Right), out var outcomes))
        {
            RecordOutcomes(syntax, Join(present, other.End with { SmartCasts = outcomes.WhenTrue }), Join(present, other.End with { SmartCasts = outcomes.WhenFalse }));
        }
    }

    /// <summary>
    /// Gets how two parts end that run one after the other.
    /// </summary>
    private static PathEndKind Last(PathEndKind first, PathEndKind second) => (PathEndKind)Math.Max((int)first, (int)second);

    /// <summary>
    /// Records how the conditional <paramref name="syntax"/> ends: where the ends of its <paramref name="branches"/> meet, unless
    /// <paramref name="start"/>, that of its condition or subject in <paramref name="context"/>, is no end that they run after.
    /// </summary>
    private void RecordConditional(Expression syntax, BindingContext context, PathEndKind start, params IEnumerable<ValueEnds> branches)
    {
        List<ValueEnds> all = [.. branches];
        var ends = all.Aggregate((left, right) => !left.Differ && !right.Differ ? ValueEnds.Same(Join(left.End, right.End))
            : new(Join(left.End, right.End), Join(left.WhenNull, right.WhenNull), Join(left.WhenPresent, right.WhenPresent)));

        // Where every branch arrives, it makes no difference what the conditions test.
        var conditions = ConditionsOf(syntax);
        if (start == PathEndKind.Continues && !conditions.Exists(IsBrokenOff)
            && (all.TrueForAll(static branch => branch.End.Kind == PathEndKind.Continues)
                || all.TrueForAll(static branch => branch.End.Kind != PathEndKind.Leaves) && HasOnlyErrorsAboutNull(syntax, conditions)))
        {
            ends = ends.Select(end => WithoutTestsIn(conditions, context, end));
        }

        RecordEnds(syntax, start == PathEndKind.Continues ? ends : ends.Select(end => end with { Kind = start }), context);
    }

    /// <summary>
    /// Gets the conditions of the conditional <paramref name="syntax"/>, and the subject that they test.
    /// </summary>
    private static List<SyntaxNode> ConditionsOf(Expression syntax) => syntax switch
    {
        IfExpression conditional => [conditional.Condition],
        TernaryExpression ternary => [ternary.Condition],
        WhenExpression { Subject: { } subject, Entries: var entries } => [subject, .. entries.SelectMany(static entry => entry.Conditions)],
        WhenExpression { Entries: var entries } => [.. entries.SelectMany(static entry => entry.Conditions)],
        _ => [],
    };

    /// <summary>
    /// Gets whether the errors in <paramref name="syntax"/>, but not in its <paramref name="conditions"/>, are all caused by null. A call with such
    /// an error calls a function that is known, so it does not count as one that may leave.
    /// </summary>
    private bool HasOnlyErrorsAboutNull(Expression syntax, List<SyntaxNode> conditions)
        => _diagnostics.Where(error => error.Severity == DiagnosticSeverity.Error && Contains(syntax, error) && !conditions.Exists(condition => Contains(condition, error)))
            .ToList() is { Count: > 0 } errors && errors.TrueForAll(static error => error.IsCausedByNull);

    private static bool Contains(SyntaxNode code, Diagnostic error) => code.Span.Start <= error.Span.Start && error.Span.End <= code.Span.End;

    /// <summary>
    /// Returns <paramref name="end"/> with what <see cref="SmartCasts.WithUnknownTest"/> adds.
    /// </summary>
    private static PathEnd WithUnknownTest(PathEnd end, SyntaxNode test, StableValue? value = null)
        => end with { SmartCasts = end.SmartCasts.WithUnknownTest(test, value) };

    /// <summary>
    /// Returns <paramref name="end"/> without the <see cref="SmartCasts.UnknownTests"/> in <paramref name="code"/>, the first of which is bound in
    /// <paramref name="context"/>.
    /// </summary>
    private static PathEnd WithoutTestsIn(List<SyntaxNode> code, BindingContext context, PathEnd end)
    {
        var (ofAny, ofOne) = end.SmartCasts.UnknownTests;
        UnknownTests others = new(IsInCode(ofAny) ? 0 : ofAny, ofOne.RemoveRange(ofOne.Where(test => IsInCode(test.Value)).Select(static test => test.Key)));
        return end with { SmartCasts = end.SmartCasts.WithUnknownTests(others.With(context.SmartCasts.UnknownTests)) };

        bool IsInCode(int test) => code.Exists(part => part.Span.Start <= test && test < part.Span.End);
    }

    /// <summary>
    /// Gets how a branch in <paramref name="context"/> ends that the program does not have: it does nothing, unless the
    /// conditional needs it, which has been reported.
    /// </summary>
    private static ValueEnds EndsOfMissing(BindingContext context, bool isNeeded)
        => ValueEnds.Same(new(context.SmartCasts, isNeeded ? PathEndKind.Unknown : PathEndKind.Continues));

    /// <summary>
    /// Records how the loop <paramref name="syntax"/> in <paramref name="context"/> ends: where its condition is false, in
    /// <paramref name="end"/>, and where a <c>break</c> jumps out of <paramref name="target"/>.
    /// </summary>
    private void RecordLoop(Statement syntax, LoopTarget target, PathEnd end, BindingContext context)
        => RecordEnd(syntax, WithJumps(end, _loopJumps[target].Breaks, target, context), context);

    /// <summary>
    /// Records <paramref name="syntax"/> in <paramref name="context"/> as one of <paramref name="jumpsOf"/> <paramref name="loop"/>. Its path
    /// is of <paramref name="kind"/>, unless the code between the start of the loop and the jump always leaves. Whether the loop itself may
    /// run makes no difference.
    /// </summary>
    private void RecordJump(SyntaxNode syntax, LoopTarget loop, Func<LoopJumps, Dictionary<SyntaxNode, PathEnd>> jumpsOf, PathEndKind kind, BindingContext context)
    {
        var jumps = _loopJumps[loop];
        jumpsOf(jumps)[syntax] = new(context.SmartCasts, context.ExitsBefore == jumps.ExitsBefore ? kind : PathEndKind.Leaves);
    }

    /// <summary>
    /// Gets each jump in <paramref name="code"/>, which is in <paramref name="context"/>, to a loop around that, with how the path to it ends
    /// and where that is recorded.
    /// </summary>
    private List<(Dictionary<SyntaxNode, PathEnd> JumpsOfLoop, SyntaxNode Jump, PathEnd Path)> JumpsIn(SyntaxNode code, BindingContext context)
        => [.. from loop in context.Loops
               let jumps = _loopJumps[loop]
               from ofLoop in new[] { jumps.Breaks, jumps.Continues, jumps.Unknown }
               from jump in ofLoop
               where code.Span.Start <= jump.Key.Span.Start && jump.Key.Span.End <= code.Span.End
               select (ofLoop, jump.Key, jump.Value)];

    /// <summary>
    /// Gets how the code begins that runs after <paramref name="end"/> and after each of <paramref name="jumps"/>, which belong to
    /// <paramref name="loop"/>, one in <paramref name="context"/>. If nothing leads there, or only what a literal rules out, code with an
    /// error in the loop may have been meant to, and no <see cref="UnusedTest"/> holds.
    /// </summary>
    private PathEnd WithJumps(PathEnd end, Dictionary<SyntaxNode, PathEnd> jumps, LoopTarget loop, BindingContext context)
    {
        end = jumps.Values.Aggregate(end, Join);
        return end.Kind == PathEndKind.Leaves || end.SmartCasts.LiteralsAgainst > context.SmartCasts.LiteralsAgainst
            ? _loopJumps[loop].Unknown.Values.Aggregate(end, (joined, jump) => Join(joined, jump with { SmartCasts = jump.SmartCasts.WithUnusedTests(SmartCasts.None.UnusedTests) }))
            : end;
    }

    /// <summary>
    /// Gets how the code after two paths begins, where those that do not leave meet.
    /// </summary>
    private PathEnd Join(PathEnd left, PathEnd right)
    {
        if (left.Kind != right.Kind && (left.Kind == PathEndKind.Leaves || right.Kind == PathEndKind.Leaves))
            return left.Kind == PathEndKind.Leaves ? right : left;

        var joined = Join(left.SmartCasts, right.SmartCasts);
        if (left.Kind == right.Kind)
            return left with { SmartCasts = joined };

        // If a literal rules out the path that continues, it is not known whether any path does.
        var (known, unknown) = left.Kind == PathEndKind.Continues ? (left, right) : (right, left);
        return (known.SmartCasts.LiteralsAgainst > unknown.SmartCasts.LiteralsAgainst ? unknown : known) with { SmartCasts = Uncertain(known.SmartCasts, joined) };
    }

    /// <summary>
    /// Gets what is proved on one path where another one, of which it is not known whether it leaves, may arrive too: then only
    /// what is <paramref name="shared"/> holds. The type of a value for which that makes a difference is not known.
    /// </summary>
    private static SmartCasts Uncertain(SmartCasts proved, SmartCasts shared)
        => proved.Values
            .Where(value => proved.TypesOf(value).Any(known => !Contains(shared.TypesOf(value), known.Type)))
            .Aggregate(shared, (casts, value) => casts.With(value, proved.TypesOf(value).Add(new(TypeSymbol.Error, ProvedType.Declared))))
            .WithUnknownTests(shared.UnknownTests.With(proved.UnknownTests));

    /// <summary>
    /// Gets how <paramref name="error"/>, code in <paramref name="context"/> that the parser skipped, ends. What a condition in it tests is not known.
    /// </summary>
    private static PathEnd EndOfSkipped(ErrorExpression error, BindingContext context)
    {
        PathEnd end = new(context.SmartCasts.WithUnknown(NamesSkippedIn(error)), PathEndKind.Unknown);
        return error.SkippedTokens.Any(static token => token.Kind is TokenKind.IfKeyword or TokenKind.WhileKeyword or TokenKind.WhenKeyword)
            ? WithUnknownTest(end, error)
            : end;
    }

    /// <summary>
    /// Gets the names in <paramref name="error"/>, code that the parser skipped, if it may test one, as in
    /// <c>if x == null return</c> or <c>if String.IsNullOrEmpty(x) return</c>.
    /// </summary>
    private static IEnumerable<string> NamesSkippedIn(ErrorExpression error)
        => error.SkippedTokens.Any(static token => token.Kind is TokenKind.NullKeyword or TokenKind.IsKeyword or TokenKind.AsKeyword or TokenKind.Bang or TokenKind.QuestionQuestion)
            || error.SkippedTokens.Zip(error.SkippedTokens.Skip(1)).Any(static tokens => tokens is ({ Kind: TokenKind.Identifier }, { Kind: TokenKind.OpenParen }))
            ? error.SkippedTokens.Where(static token => token.Kind == TokenKind.Identifier).Select(static token => token.Value).OfType<string>()
            : [];

    /// <summary>
    /// Gets the names of the variables and properties that <paramref name="code"/> tests, or only of those about which it proves
    /// something once it completes, without the parts that are bound and have recorded what they prove. A call of a .NET method
    /// may prove something either way.
    /// </summary>
    private IEnumerable<string> NamesTestedIn(SyntaxNode code, bool onlyAssertions, BindingContext context)
    {
        List<string> names = [];
        Stack<SyntaxNode> rest = new([code]);
        while (rest.TryPop(out var part))
        {
            if (_ends.ContainsKey(part))
                continue;

            var tested = part switch
            {
                UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var value } => value,
                AsExpression { IsSafe: false, Expression: var value } => value,
                BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing, Left: var value } => value,
                _ when onlyAssertions => null,
                BinaryExpression { Left: LiteralExpression { Kind: LiteralKind.Null }, Right: var value } => value,
                BinaryExpression { Right: LiteralExpression { Kind: LiteralKind.Null }, Left: var value } => value,
                IsExpression { Expression: var value } => value,
                _ => null,
            };
            var name = tested is null ? null : WithoutParentheses(tested) switch
            {
                IdentifierExpression identifier => identifier.Name,
                MemberAccessExpression member => member.Name,
                _ => null,
            };
            if (name is not null)
                names.Add(name);
            if (part is ErrorExpression error)
                names.AddRange(NamesSkippedIn(error));
            if (part is CallExpression call && MayMeanDotNetCall(call, context))
                names.AddRange(NamesPassedIn(call.Arguments, context));
            foreach (var child in part.Children)
                rest.Push(child);
        }

        return names;
    }

    /// <summary>
    /// Gets whether <paramref name="call"/>, one in <paramref name="context"/> with an error or in code that is not bound, may be
    /// meant to call a .NET method or constructor, which can prove something for its arguments (rule 10.1.1).
    /// </summary>
    private bool MayMeanDotNetCall(CallExpression call, BindingContext context) => !_knownCalls.Contains(call) && call.Callee switch
    {
        MemberAccessExpression => true,
        ImplicitMemberExpression => !context.IsInArgument,
        IdentifierExpression { Name: var name } => LookupFunctionLevels(name, context) is { Count: > 0 } levels
            ? levels.Exists(static level => level.Functions.Any(static function => function is MetadataFunction))
            : context.EnclosingType is { } type && MayHaveDotNetMembers(type)
                || LookUpType(name, context.Scope) is { } types && types.Types.Any(static type => type.Type is MetadataTypeSymbol),
        _ => false,
    };

    /// <summary>
    /// Records that <paramref name="call"/>, which none of <paramref name="candidates"/> accepts, proves nothing if none of them
    /// ever does and no other function can be meant.
    /// </summary>
    private void RecordFailure(SyntaxNode call, Candidates candidates)
    {
        if (candidates is { Levels.IsEmpty: false, UnresolvedType: null, MayMissInherited: false, MayMissConstructors: false }
            && candidates.OnOtherTypes.Select(static other => other.Candidates).Prepend(candidates).SelectMany(static all => all.Levels)
                .All(static level => level.All(static function => function.Parameters.All(static parameter => parameter.NotNullAfter == CallResults.None))))
        {
            _knownCalls.Add(call);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may have members of a .NET type: it is one, extends or implements one, or has a
    /// supertype that is not known.
    /// </summary>
    private static bool MayHaveDotNetMembers(TypeSymbol type)
        => type is not DeclaredTypeSymbol declared
            || declared.HasUnknownSupertypes
            || DotNetPartOf(declared) is not null
            || declared.AllInterfaces.Any(static @interface => @interface is MetadataTypeSymbol);

    /// <summary>
    /// Gets the names of those of <paramref name="arguments"/> that may be null.
    /// </summary>
    private IEnumerable<string> NamesPassedIn(SeparatedList<Argument> arguments, BindingContext context)
        => arguments.Select(argument => WithoutParentheses(argument.Expression) switch
        {
            IdentifierExpression name when LookUpValue(name, context) is not (VariableSymbol { Type: not NullableTypeSymbol } or ParameterSymbol { Type: not NullableTypeSymbol }) => name.Name,
            MemberAccessExpression member => member.Name,
            _ => null,
        }).OfType<string>();

    /// <summary>
    /// Returns <paramref name="smartCasts"/>, what is proved after a call in <paramref name="context"/> with an error, which may be meant
    /// to prove that <paramref name="arguments"/> are not null: what only holds then may hold too.
    /// </summary>
    private SmartCasts WithUnknownProofs(SeparatedList<Argument> arguments, SmartCasts smartCasts, BindingContext context)
        => arguments.Select(argument => EndsOf(argument.Expression, context)).Where(static ends => ends.Differ)
            .Aggregate(smartCasts, static (known, ends) => Both(known, Uncertain(ends.WhenPresent.SmartCasts, ends.End.SmartCasts), ends.End.SmartCasts));

    /// <summary>
    /// How code ends.
    /// </summary>
    /// <param name="SmartCasts">What is proved there. After a jump, this is for the code that never runs.</param>
    /// <param name="Kind">Whether the code after it runs.</param>
    private readonly record struct PathEnd(SmartCasts SmartCasts, PathEndKind Kind)
    {
        /// <summary>
        /// Gets what was proved where the code begins, all of which holds at its end too, or <see langword="null"/> if that is not recorded.
        /// </summary>
        public SmartCasts? Before { get; init; }
    }

    /// <summary>
    /// How an expression ends for each value that it may have.
    /// </summary>
    /// <param name="End">How it ends, whatever the value is.</param>
    /// <param name="WhenNull">How it ends where it is null, which leaves if the expression is a receiver that never is.</param>
    /// <param name="WhenPresent">How it ends where it is not null.</param>
    private readonly record struct ValueEnds(PathEnd End, PathEnd WhenNull, PathEnd WhenPresent)
    {
        /// <summary>
        /// Gets whether the value makes a difference.
        /// </summary>
        public bool Differ => WhenNull != WhenPresent;

        /// <summary>
        /// Gets the ends of an expression that ends in <paramref name="end"/> for every value.
        /// </summary>
        public static ValueEnds Same(PathEnd end) => new(end, end, end);

        /// <summary>
        /// Gets these ends after other code that ends as <paramref name="kind"/> says.
        /// </summary>
        public ValueEnds After(PathEndKind kind) => kind == PathEndKind.Continues ? this : Select(end => end with { Kind = Last(kind, end.Kind) });

        /// <summary>
        /// Gets what <paramref name="change"/> makes of each end.
        /// </summary>
        public ValueEnds Select(Func<PathEnd, PathEnd> change) => Differ ? new(change(End), change(WhenNull), change(WhenPresent)) : Same(change(End));
    }

    /// <summary>
    /// The jumps in a loop, each with how the path to it ends. What a trial binding found is replaced by the binding after it.
    /// </summary>
    /// <param name="exitsBefore">The <see cref="BindingContext.ExitsBefore"/> where the loop begins.</param>
    private sealed class LoopJumps(int exitsBefore)
    {
        /// <summary>
        /// Gets the <see cref="BindingContext.ExitsBefore"/> where the loop begins. A jump with more of them never runs, even if the loop does.
        /// </summary>
        public int ExitsBefore { get; } = exitsBefore;

        /// <summary>
        /// Gets each <c>break</c> out of the loop.
        /// </summary>
        public Dictionary<SyntaxNode, PathEnd> Breaks { get; } = [];

        /// <summary>
        /// Gets each <c>continue</c> of the loop.
        /// </summary>
        public Dictionary<SyntaxNode, PathEnd> Continues { get; } = [];

        /// <summary>
        /// Gets the code with an error that may have been meant to be one of these.
        /// </summary>
        public Dictionary<SyntaxNode, PathEnd> Unknown { get; } = [];
    }

    /// <summary>
    /// Whether the code after other code runs.
    /// </summary>
    private enum PathEndKind
    {
        /// <summary>It may run.</summary>
        Continues,

        /// <summary>This is not known, because of an error that has been reported.</summary>
        Unknown,

        /// <summary>It never runs, because every path ends in a jump or in a loop without an end.</summary>
        Leaves,
    }
}
