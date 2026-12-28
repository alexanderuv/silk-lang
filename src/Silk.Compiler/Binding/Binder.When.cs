using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>when</c>: the entries' conditions are tested in order, up to the first match,
/// and the bodies unify like the branches of an <c>if</c> expression.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds a <c>when</c> as a <see cref="BoundWhenExpression"/>, which the lowerer
    /// later rewrites into a chain of <c>if</c>s.
    /// </summary>
    /// <param name="syntax">The <c>when</c>.</param>
    /// <param name="context">The context at the <c>when</c>.</param>
    /// <param name="use">
    /// How the value is used: where it is, the bodies must unify, and <c>else</c> is
    /// required unless the entries cover every value of a <c>Bool</c> or <c>Bool?</c> subject, or may do so
    /// because of an error, or because the type of the subject is <c>sealed</c>, which is not supported yet.
    /// </param>
    private FlexibleValue BindWhen(WhenExpression syntax, BindingContext context, ExpressionUse use)
    {
        var entries = syntax.Entries;
        for (var i = 0; i < entries.Length - 1; i++)
        {
            if (entries[i].IsElse)
            {
                var elseKeyword = entries[i].ElseKeyword ?? throw new UnreachableException("An else entry has an else keyword.");
                _diagnostics.Report(DiagnosticDescriptors.Binder.WhenElseNotLast, elseKeyword.Span);
            }
        }

        // The subject is evaluated once, into a local that the conditions test.
        BoundExpression? subjectValue = null;
        VariableSymbol? subjectVariable = null;
        BoundVariableExpression? subject = null;
        var start = context;
        var subjectEnd = PathEndKind.Continues;
        if (syntax.Subject is not null)
        {
            subjectValue = BindExpression(syntax.Subject, context);
            subjectEnd = EndOf(syntax.Subject, context).Kind;
            context = After(syntax.Subject, context);
            if (IsAssumedPresent(subjectValue))
                subjectValue = WithoutSmartCast(subjectValue);
            subjectVariable = new VariableSymbol("<subject>", CheckHasOwnType(subjectValue) ? subjectValue.Type : TypeSymbol.Error);
            subject = new BoundVariableExpression(syntax.Subject, subjectVariable);
            if (FindTestedValue(syntax.Subject, subjectValue, context) is { } stable)
                _subjectValues.Add(subjectVariable, stable);
            else
                context = context with { SmartCasts = context.SmartCasts.With(new(subjectVariable), [.. AsEachType(subjectValue).Select(static (typed, i) => new ProvedType(typed.Type, -i))]) };
            _subjects.Add(subjectVariable, subjectValue);
        }

        List<FlexibleWhenEntry> tests = [];
        List<ValueEnds> ends = [];
        FlexibleValue? elseBody = null;
        var covered = new WhenCoverage();

        foreach (var entry in entries)
        {
            var bodyContext = context;
            var conditions = entry.IsElse ? null : BindWhenConditions(entry, subject, covered, ref context, out bodyContext);
            bodyContext = AfterMistakes(covered, bodyContext);
            var body = BindBranch(entry.Body, bodyContext, use);
            ends.Add(EndsOfBranch(entry.Body, body, bodyContext));
            if (conditions is null)
                elseBody = body;
            else
                tests.Add(new FlexibleWhenEntry(entry, conditions, body));
        }

        // A Bool subject tested against true, false and null, if it may be that, is covered whatever its
        // value, so if every earlier entry fails the last one must match.
        var mayBeMissing = elseBody is null && tests.Count > 0;
        var isBool = subject?.Type.NonNullable == TypeSymbol.Bool;
        var unmatched = subject is null ? null : ReadSubject(subject, context).Type;
        var uncovered = 2 - covered.Bools.Count + (unmatched is NullableTypeSymbol ? 1 : 0);
        var isExhaustive = mayBeMissing && isBool && uncovered == 0 && unmatched != TypeSymbol.Error;

        // An error in the subject or a condition, or the 'sealed' of the subject, has been reported, and the entries may cover
        // its values, or not.
        var mayBeExhaustive = mayBeMissing && !isExhaustive
            && (unmatched == TypeSymbol.Error
                || isBool && uncovered <= covered.UnknownValues
                || subject?.Type.NonNullable is DeclaredTypeSymbol { Declaration.Modifiers: var modifiers } && modifiers.Any(static modifier => modifier.Kind == ModifierKind.Sealed));

        if (elseBody is null && !isExhaustive)
            ends.Add(EndsOfMissing(AfterMistakes(covered, context), isNeeded: use.IsValueUsed || mayBeExhaustive));

        // Nothing reads the local of the subject after the 'when'.
        var local = subjectVariable is null ? null : new StableValue(subjectVariable);
        RecordConditional(syntax, start, subjectEnd, [.. local is null ? ends : ends.Select(branch => branch.Select(end => end with { SmartCasts = end.SmartCasts.Without(local) }))]);

        TypeSymbol type = TypeSymbol.Unit;
        if (use.IsValueUsed)
        {
            if (elseBody is null && !isExhaustive && !mayBeExhaustive)
            {
                // Only an exhaustive subject can do without else (rule 5.10.6).
                _diagnostics.Report(DiagnosticDescriptors.Binder.WhenExpressionMissingElse, syntax.WhenKeyword.Span);
                return new FlexibleWhen(syntax, subjectValue, subjectVariable, tests, MissingElse(syntax), isExhaustive, TypeSymbol.Error);
            }

            List<FlexibleValue> branches = [.. tests.Select(static test => test.Body)];
            if (elseBody is not null)
                branches.Add(elseBody);

            type = UnifyBranches(syntax.WhenKeyword.Span, "when", branches, use);
        }

        // What happens to a value that no entry covers is then unknown too.
        if (mayBeExhaustive)
            elseBody = new SettledValue(new BoundErrorExpression(syntax, BoundErrorKind.UnmatchedWhen));

        return new FlexibleWhen(syntax, subjectValue, subjectVariable, tests, elseBody, isExhaustive, type);
    }

    /// <summary>
    /// Binds the conditions of an entry, in order. Each one runs where the ones before it were false, and what they prove holds in it.
    /// </summary>
    /// <param name="entry">The entry whose conditions to bind.</param>
    /// <param name="subject">
    /// A read of the subject's local, or <see langword="null"/> for a subjectless <c>when</c>.
    /// Each condition gets a read of its own, so no node appears twice in the tree.
    /// </param>
    /// <param name="covered">What earlier conditions tested the subject for.</param>
    /// <param name="context">The context at the entry, and then the one where none of its conditions holds.</param>
    /// <param name="bodyContext">The context of the body, where only what each of the conditions proves holds (rule 7.12.1).</param>
    private List<BoundExpression> BindWhenConditions(
        WhenEntry entry, BoundVariableExpression? subject, WhenCoverage covered, ref BindingContext context, out BindingContext bodyContext)
    {
        List<BoundExpression> conditions = [];
        bodyContext = context;
        foreach (var condition in entry.Conditions)
        {
            conditions.Add(subject is null ? BindWhenCondition(condition, context) : BindSubjectCondition(condition, subject, covered, context));
            if (subject?.Type == TypeSymbol.Error)
                RecordUnknownOutcomes(condition, (Expression)subject.Syntax!, context);

            // Only without a subject is the value of the expression that of the condition.
            SyntaxNode test = subject is null && condition is ExpressionWhenCondition { Expression: var expression } ? expression : condition;
            var matched = After(test, true, context);
            bodyContext = conditions.Count == 1 ? matched : bodyContext with { SmartCasts = Join(bodyContext.SmartCasts, matched.SmartCasts) };
            context = After(test, false, context);
        }

        return conditions;
    }

    /// <summary>
    /// Gets <paramref name="context"/>, one after conditions of a <c>when</c>, with what they prove not known if one of the
    /// <see cref="WhenCoverage.Mistakes"/> among them may be meant to be null. The conditions after them are not bound in it: which values are
    /// left does not depend on that.
    /// </summary>
    private BindingContext AfterMistakes(WhenCoverage covered, BindingContext context)
    {
        foreach (var (test, subject) in covered.Mistakes)
        {
            if (subject.Type is NullableTypeSymbol)
                context = After(WithUnknownType(test, tested: null, subject, new(context.SmartCasts, PathEndKind.Continues), context), context);
            else if (!IsKnownToBeTested((Expression)subject.Syntax!, subject))
                context = context with { SmartCasts = AfterUnknownTest(test.Expression, context.SmartCasts, context) };
        }

        return context;
    }

    /// <summary>
    /// Reads the local of <paramref name="subject"/> as the type that the conditions before <paramref name="context"/> prove for
    /// it. It cannot change, whatever the subject is (rule 5.10.5).
    /// </summary>
    private BoundExpression ReadSubject(BoundVariableExpression subject, BindingContext context)
        => SmartCast(subject.Syntax!, new BoundVariableExpression(subject.Syntax, subject.Variable), context);

    /// <summary>
    /// Binds a condition of a subjectless <c>when</c>, which must be a <c>Bool</c>.
    /// </summary>
    private BoundExpression BindWhenCondition(WhenCondition condition, BindingContext context)
    {
        switch (condition)
        {
            case ExpressionWhenCondition e:
                return BindCondition(e.Expression, context);
            case InWhenCondition e:
                _diagnostics.Report(DiagnosticDescriptors.Binder.WhenConditionNeedsSubject, e.Span, e.IsNegated ? "!in" : "in");
                return new BoundErrorExpression(e);
            case IsWhenCondition e:
                _diagnostics.Report(DiagnosticDescriptors.Binder.WhenConditionNeedsSubject, e.Span, e.IsNegated ? "!is" : "is");
                return new BoundErrorExpression(e);
            default:
                throw new UnreachableException($"Unexpected 'when' condition '{condition.GetType().Name}'.");
        }
    }

    /// <summary>
    /// Binds a condition that tests the subject: a value it must equal by the rules
    /// of <c>==</c>, a range it must (<c>in</c>) or must not (<c>!in</c>) lie in, or a type it must
    /// (<c>is</c>) or must not (<c>!is</c>) have.
    /// </summary>
    private BoundExpression BindSubjectCondition(WhenCondition condition, BoundVariableExpression subjectRead, WhenCoverage covered, BindingContext context)
    {
        var subject = ReadSubject(subjectRead, context);

        // What the subject proves was recorded before the condition, which may change what the subject has tested.
        var subjectSyntax = WithoutParentheses((Expression)subjectRead.Syntax);
        if (_valueEnds.TryGetValue(subjectSyntax, out var ends))
            _valueEnds[subjectSyntax] = ends.Select(end => end with { SmartCasts = WithoutTestsOfChangedIn(condition, end.SmartCasts, onlyUnbound: false) });
        switch (condition)
        {
            case ExpressionWhenCondition e:
                var value = BindExpression(e.Expression, context, ExpressionUse.ComparedWith(subject.Type));
                _conditionOutcomes.Remove(e);
                if (value.Type == TypeSymbol.Null)
                    return BindNullCondition(e, subject, value, wasNullable: subjectRead.Type is NullableTypeSymbol && !IsAssumedPresent(subject), context);

                if (subjectRead.Type.NonNullable == TypeSymbol.Bool && value is BoundLiteralExpression { Value.Type: SpecialType.Bool } literal
                    && !covered.Bools.Add(literal.Value.BooleanValue))
                {
                    _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateWhenValue, e.Span, literal.Value.ToString());
                }

                // Only values that are not null are equal to one that never is.
                var whenEqual = ExcludesNull(value) ? EndsOfTested(e, tested: null, subject, context).WhenPresent : EndOfParts(e, context);
                RecordEquality(
                    e, (null, subject), (e.Expression, value), isEqual: true,
                    ExcludesNull(subject) ? AfterPresent(e, e.Expression, whenEqual, context) : whenEqual, EndOfParts(e, context), context);
                if (value.Type == TypeSymbol.Error && _diagnostics.HasErrorsAfter(0, e.Span))
                    covered.Mistakes.Add((e, subject));
                var comparison = BindBinaryOperator(e, BinaryOperatorKind.Equals, e.Span, "==", subject, value, context);
                if (comparison is BoundErrorExpression)
                {
                    ForgetUnusedTest(e, context);
                    covered.UnknownValues++;
                }

                return comparison;

            case InWhenCondition e:
                if (WithoutParentheses(e.Range) is RangeExpression range)
                    return BindRangeTest(e, subject, range, context);

                if (!ReportCoalescedRange(WithoutParentheses(e.Range)))
                    ReportUnsupported(e.Range.Span, "An 'in' condition over anything but a range");
                return new BoundErrorExpression(e);

            case IsWhenCondition e:
                return BindTypeTest(e, subject, e.BangToken, e.IsKeyword, e.Type, context, covered.Types);

            default:
                throw new UnreachableException($"Unexpected 'when' condition '{condition.GetType().Name}'.");
        }
    }

    /// <summary>
    /// Binds the condition <c>null</c>, and warns if the subject is never null there: because an earlier condition covers null, if
    /// the subject <paramref name="wasNullable"/> before the first one (rule 5.10.6), or because of its type (rule 7.11.1).
    /// </summary>
    private BoundExpression BindNullCondition(ExpressionWhenCondition condition, BoundExpression subject, BoundExpression @null, bool wasNullable, BindingContext context)
    {
        var ends = EndsOfTested(condition, tested: null, subject, context);
        RecordTest(condition, tested: null, subject, whenTrue: null, whenFalse: subject.Type.NonNullable, ends.WhenNull, ends.WhenPresent, context);
        if (wasNullable && subject.Type.HasValue && subject.Type is not NullableTypeSymbol)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateWhenValue, condition.Span, "null");
            subject = AsNullable(subject);
        }

        return BindBinaryOperator(
            condition, BinaryOperatorKind.Equals, condition.Span, "==", ComparedWithNull(BinaryOperatorKind.Equals, condition.Span, subject), @null, context);
    }

    /// <summary>
    /// Binds <c>in range</c> or <c>!in range</c> on the subject. The bounds and the
    /// subject are compared in the subject's type if the bounds settle on it (literals
    /// adapt), otherwise in the range's element type if the subject converts to it, as a
    /// <c>Char</c> does to <c>Int</c> and <c>Long</c>.
    /// </summary>
    private BoundExpression BindRangeTest(InWhenCondition condition, BoundExpression subject, RangeExpression range, BindingContext context)
    {
        var use = ExpressionUse.ComparedWith(subject.Type);
        var lower = BindFlexible(range.Start, context, use);
        var upper = BindFlexible(range.End, After(range.Start, context), use);
        RecordRange(condition.Range, range, context);
        if (subject.Type == TypeSymbol.Error)
            return Reject();

        var subjectType = subject.Type;
        TypeSymbol type;
        if (BoundsFit(subjectType))
        {
            type = subjectType;
        }
        else
        {
            var elementType = RangeElementType(range, lower, upper);
            if (elementType == TypeSymbol.Error)
                return Reject();

            if (!Conversions.IsImplicit(subjectType, elementType))
            {
                var (subjectName, elementName) = TypeNames.Of(subjectType, elementType);
                ImmutableArray<DiagnosticNote> notes = [];
                if (subjectType is NullableTypeSymbol { UnderlyingType: var underlying } && (BoundsFit(underlying) || Conversions.IsImplicit(underlying, elementType)))
                {
                    // Once an earlier entry handles null, the subject is not null here and in the entries after this one.
                    notes = [new(subject.Syntax!.Span, $"'{subjectName}' may be null; handle 'null' in an earlier entry")];
                    var present = EndsOfTested(condition, tested: null, subject, context).WhenPresent;
                    RecordTest(condition, tested: null, subject, whenTrue: TypeSymbol.Error, whenFalse: TypeSymbol.Error, present, present, context);
                }

                var count = _diagnostics.Count;
                _diagnostics.Report(DiagnosticDescriptors.Binder.SubjectNotInRangeType, condition.Span, notes, subjectName, elementName);
                NoteUnusedTest(count, subject, value => BoundsFit(value.Type) || Conversions.IsImplicit(value.Type, elementType));
                return Reject();
            }

            type = elementType;
        }

        return new BoundRangeTestExpression(condition,
            BindConversion(subject, type), BindConversion(lower, type), BindConversion(upper, type),
            range.IsInclusive, condition.IsNegated);

        bool BoundsFit(TypeSymbol type)
            => type.IsInteger && lower.Type.IsInteger && upper.Type.IsInteger && CanSettle(lower, type) && CanSettle(upper, type);

        BoundErrorExpression Reject()
        {
            // The conditionals among the bounds are followed all the same (see BoundProgram.Conditionals).
            _ = Settle(lower);
            _ = Settle(upper);
            return new BoundErrorExpression(condition);
        }
    }

    /// <summary>
    /// What the conditions of a <c>when</c> bound so far test its subject for, so that a later one that can never match is
    /// found.
    /// </summary>
    private sealed class WhenCoverage
    {
        /// <summary>
        /// Gets the <c>Bool</c> values that the subject is compared with.
        /// </summary>
        public HashSet<bool> Bools { get; } = [];

        /// <summary>
        /// Gets the types of the <c>is</c> conditions.
        /// </summary>
        public List<TypeSymbol> Types { get; } = [];

        /// <summary>
        /// Gets the value conditions with an error of their own, each with the subject that it tests.
        /// </summary>
        public List<(ExpressionWhenCondition Test, BoundExpression Subject)> Mistakes { get; } = [];

        /// <summary>
        /// Gets or sets the number of value conditions with an error, each of which may be meant to be any value.
        /// </summary>
        public int UnknownValues { get; set; }
    }
}
