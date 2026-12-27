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
    /// required unless the entries cover every value of a <c>Bool</c> subject, or may do so
    /// because the type of the subject is not known or is <c>sealed</c>, which is not supported yet.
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
        var subjectEnd = PathEndKind.Continues;
        if (syntax.Subject is not null)
        {
            subjectValue = BindExpression(syntax.Subject, context);
            subjectEnd = EndOf(syntax.Subject, context).Kind;
            context = After(syntax.Subject, context);
            subjectVariable = new VariableSymbol("<subject>", CheckHasOwnType(subjectValue) ? subjectValue.Type : TypeSymbol.Error);
            RecordPlatformValue(subjectVariable, subjectValue);
            subject = new BoundVariableExpression(syntax.Subject, subjectVariable);
        }

        List<FlexibleWhenEntry> tests = [];
        FlexibleValue? elseBody = null;
        WhenCoverage covered = new([], []);

        foreach (var entry in entries)
        {
            var conditions = entry.IsElse ? null : BindWhenConditions(entry, subject, covered, context);
            var body = BindBranch(entry.Body, context, use);
            if (conditions is null)
                elseBody = body;
            else
                tests.Add(new FlexibleWhenEntry(entry, conditions, body));
        }

        // The type of the subject, or its 'sealed', has been reported, and the entries may cover its values, or not.
        var mayBeExhaustive = elseBody is null && tests.Count > 0
            && (subject?.Type == TypeSymbol.Error
                || subject?.Type is DeclaredTypeSymbol { Declaration.Modifiers: var modifiers } && modifiers.Any(static modifier => modifier.Kind == ModifierKind.Sealed));

        // A Bool subject tested against both true and false is covered whatever its
        // value, so if every earlier entry fails the last one must match.
        var isExhaustive = elseBody is null && tests.Count > 0 && covered.Bools.Count == 2;

        var ends = entries.Select(entry => EndOf(entry.Body, context));
        RecordConditional(syntax, subjectEnd, elseBody is null && !isExhaustive ? ends.Append(EndOfMissing(context, isNeeded: use.IsValueUsed || mayBeExhaustive)) : ends);

        TypeSymbol type = TypeSymbol.Unit;
        if (use.IsValueUsed)
        {
            if (elseBody is null && !isExhaustive && !mayBeExhaustive)
            {
                // Only an exhaustive Bool subject can do without else (rule 5.10).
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
    /// Binds the conditions of an entry, in order.
    /// </summary>
    /// <param name="entry">The entry whose conditions to bind.</param>
    /// <param name="subject">
    /// A read of the subject's local, or <see langword="null"/> for a subjectless <c>when</c>.
    /// Each condition gets a read of its own, so no node appears twice in the tree.
    /// </param>
    /// <param name="covered">What earlier conditions tested the subject for.</param>
    /// <param name="context">The context at the <c>when</c>.</param>
    private List<BoundExpression> BindWhenConditions(WhenEntry entry, BoundVariableExpression? subject, WhenCoverage covered, BindingContext context)
        => entry.Conditions
            .Select(condition => subject is null
                ? BindWhenCondition(condition, context)
                : BindSubjectCondition(condition, new BoundVariableExpression(subject.Syntax, subject.Variable), covered, context))
            .ToList();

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
    private BoundExpression BindSubjectCondition(WhenCondition condition, BoundExpression subject, WhenCoverage covered, BindingContext context)
    {
        switch (condition)
        {
            case ExpressionWhenCondition e:
                var value = BindExpression(e.Expression, context, ExpressionUse.ComparedWith(subject.Type));
                if (subject.Type == TypeSymbol.Bool && value is BoundLiteralExpression { Value.Type: SpecialType.Bool } literal
                    && !covered.Bools.Add(literal.Value.BooleanValue))
                {
                    _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateWhenValue, e.Span, literal.Value.ToString());
                }

                return BindBinaryOperator(e, BinaryOperatorKind.Equals, e.Span, "==", subject, value);

            case InWhenCondition e:
                if (WithoutParentheses(e.Range) is RangeExpression range)
                    return BindRangeTest(e, subject, range, context);

                ReportUnsupported(e.Range.Span, "An 'in' condition over anything but a range");
                return new BoundErrorExpression(e);

            case IsWhenCondition e:
                return BindTypeTest(e, subject, e.BangToken, e.IsKeyword, e.Type, context, covered.Types);

            default:
                throw new UnreachableException($"Unexpected 'when' condition '{condition.GetType().Name}'.");
        }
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
        var upper = BindFlexible(range.End, context, use);
        if (subject.Type == TypeSymbol.Error)
            return Reject();

        var subjectType = subject.Type;
        TypeSymbol type;
        if (subjectType.IsInteger && lower.Type.IsInteger && upper.Type.IsInteger && CanSettle(lower, subjectType) && CanSettle(upper, subjectType))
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
                _diagnostics.Report(DiagnosticDescriptors.Binder.SubjectNotInRangeType, condition.Span, subjectName, elementName);
                return Reject();
            }

            type = elementType;
        }

        return new BoundRangeTestExpression(condition,
            BindConversion(subject, type), BindConversion(lower, type), BindConversion(upper, type),
            range.IsInclusive, condition.IsNegated);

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
    /// <param name="Bools">The <c>Bool</c> values that the subject is compared with.</param>
    /// <param name="Types">The types of the <c>is</c> conditions.</param>
    private sealed record WhenCoverage(HashSet<bool> Bools, List<TypeSymbol> Types);
}
