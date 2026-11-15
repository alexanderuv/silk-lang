using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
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
    /// <param name="isUsedAsValue">
    /// Whether the value is used: then the bodies must unify, and <c>else</c> is required
    /// unless the entries cover every value of a <c>Bool</c> subject.
    /// </param>
    /// <param name="context">The context at the <c>when</c>.</param>
    private BoundExpression BindWhen(WhenExpression syntax, bool isUsedAsValue, BindingContext context)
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
        if (syntax.Subject is not null)
        {
            subjectValue = BindExpression(syntax.Subject, context);
            subjectVariable = new VariableSymbol("<subject>", CheckHasValue(subjectValue) ? subjectValue.Type : TypeSymbol.Error);
            subject = new BoundVariableExpression(syntax.Subject, subjectVariable);
        }

        List<(WhenEntry Entry, IReadOnlyList<BoundExpression> Conditions)> tests = [];
        List<BoundExpression> bodies = [];
        BoundExpression? elseBody = null;
        HashSet<bool> coveredBools = [];

        foreach (var entry in entries)
        {
            var conditions = entry.IsElse ? null : BindWhenConditions(entry, subject, coveredBools, context);
            var body = isUsedAsValue ? BindValueBranch(entry.Body, context) : BindStatementBranch(entry.Body, context);
            if (conditions is null)
            {
                elseBody = body;
                continue;
            }

            tests.Add((entry, conditions));
            bodies.Add(body);
        }

        // A Bool subject tested against both true and false is covered whatever its
        // value, so if every earlier entry fails the last one must match.
        var isExhaustive = elseBody is null && tests.Count > 0 && coveredBools.Count == 2;

        TypeSymbol type = TypeSymbol.Unit;
        if (isUsedAsValue)
        {
            if (elseBody is null && !isExhaustive)
            {
                // Only an exhaustive Bool subject can do without else (rule 5.10).
                _diagnostics.Report(DiagnosticDescriptors.Binder.WhenExpressionMissingElse, syntax.WhenKeyword.Span);
                return new BoundErrorExpression(syntax);
            }

            var branches = elseBody is null ? bodies : [.. bodies, elseBody];
            (type, var unified) = UnifyBranches(syntax.WhenKeyword.Span, "when", branches);
            if (type == TypeSymbol.Error)
                return new BoundErrorExpression(syntax);

            bodies = [.. unified.Take(bodies.Count)];
            if (elseBody is not null)
                elseBody = unified[^1];
        }

        var boundEntries = tests.Select((test, i) => new BoundWhenEntry(test.Entry, test.Conditions, bodies[i])).ToList();
        return new BoundWhenExpression(syntax, subjectValue, subjectVariable, boundEntries, elseBody, isExhaustive, type);
    }

    /// <summary>
    /// Binds the conditions of an entry, in order.
    /// </summary>
    /// <param name="entry">The entry whose conditions to bind.</param>
    /// <param name="subject">
    /// A read of the subject's local, or <see langword="null"/> for a subjectless <c>when</c>.
    /// Each condition gets a read of its own, so no node appears twice in the tree.
    /// </param>
    /// <param name="coveredBools">The <c>Bool</c> values earlier conditions compared the subject with.</param>
    /// <param name="context">The context at the <c>when</c>.</param>
    private List<BoundExpression> BindWhenConditions(WhenEntry entry, BoundVariableExpression? subject, HashSet<bool> coveredBools, BindingContext context)
        => entry.Conditions
            .Select(condition => subject is null
                ? BindWhenCondition(condition, context)
                : BindSubjectCondition(condition, new BoundVariableExpression(subject.Syntax, subject.Variable), coveredBools, context))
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
    /// of <c>==</c>, or a range it must (<c>in</c>) or must not (<c>!in</c>) lie in.
    /// </summary>
    private BoundExpression BindSubjectCondition(WhenCondition condition, BoundExpression subject, HashSet<bool> coveredBools, BindingContext context)
    {
        switch (condition)
        {
            case ExpressionWhenCondition e:
                var value = BindExpression(e.Expression, context);
                if (subject.Type == TypeSymbol.Bool && value is BoundLiteralExpression { Value.Type: SpecialType.Bool } literal
                    && !coveredBools.Add(literal.Value.BooleanValue))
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
                ReportUnsupported(e.Span, "A type test ('is' or '!is') in 'when'");
                return new BoundErrorExpression(e);

            default:
                throw new UnreachableException($"Unexpected 'when' condition '{condition.GetType().Name}'.");
        }
    }

    /// <summary>
    /// Binds <c>in range</c> or <c>!in range</c> on the subject. The bounds and the
    /// subject are compared in the subject's type if the bounds convert to it (literals
    /// adapt), otherwise in the range's element type if the subject converts to it.
    /// </summary>
    private BoundExpression BindRangeTest(InWhenCondition condition, BoundExpression subject, RangeExpression range, BindingContext context)
    {
        var lower = BindExpression(range.Start, context);
        var upper = BindExpression(range.End, context);
        if (subject.Type == TypeSymbol.Error)
            return new BoundErrorExpression(condition);

        var subjectType = subject.Type;
        TypeSymbol type;
        if (subjectType.IsInteger && lower.Type.IsInteger && upper.Type.IsInteger && CanConvert(lower, subjectType) && CanConvert(upper, subjectType))
        {
            type = subjectType;
        }
        else
        {
            var elementType = RangeElementType(range, lower, upper);
            if (elementType == TypeSymbol.Error)
                return new BoundErrorExpression(condition);

            if (!subjectType.IsInteger || !Conversions.IsImplicit(subjectType, elementType))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.SubjectNotInRangeType, condition.Span, subjectType.Name, elementType.Name);
                return new BoundErrorExpression(condition);
            }

            type = elementType;
        }

        return new BoundRangeTestExpression(condition,
            BindConversion(subject, type), BindConversion(lower, type), BindConversion(upper, type),
            range.IsInclusive, condition.IsNegated);
    }
}
