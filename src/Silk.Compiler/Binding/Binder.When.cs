using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>when</c>, which is lowered to a chain of <c>if</c>s: the entries' conditions
/// are tested in order, up to the first match, and the bodies unify like the
/// branches of an <c>if</c> expression.
/// </summary>
public sealed partial class Binder
{
    /// <summary>
    /// Binds a <c>when</c> as an <c>if</c> chain. <c>when { c1, c2 -> a; c3 -> b; else -> e }</c>
    /// becomes <c>if c1 || c2 { a } else if c3 { b } else { e }</c>.
    /// </summary>
    /// <param name="syntax">The <c>when</c>.</param>
    /// <param name="isUsedAsValue">
    /// Whether the value is used: then the bodies must unify, and <c>else</c> is required
    /// unless the bodies have no value.
    /// </param>
    private BoundExpression BindWhen(WhenExpression syntax, bool isUsedAsValue)
    {
        var entries = syntax.Entries;
        for (var i = 0; i < entries.Length - 1; i++)
        {
            if (entries[i].IsElse)
                _diagnostics.Report(BindingDiagnostics.WhenElseNotLast, entries[i].ElseKeyword!.Value.Span);
        }

        // The subject is evaluated once, into a local that the conditions test.
        BoundVariableDeclaration? subjectDeclaration = null;
        BoundExpression? subject = null;
        if (syntax.Subject != null)
        {
            var value = BindExpression(syntax.Subject);
            var variable = new VariableSymbol("<subject>", CheckHasValue(value) ? value.Type : TypeSymbol.Error);
            subjectDeclaration = new BoundVariableDeclaration(syntax.Subject, variable, value);
            subject = new BoundVariableExpression(syntax.Subject, variable);
        }

        var tests = new List<(WhenEntry Entry, BoundExpression Condition)>();
        var bodies = new List<BoundExpression>();
        BoundExpression? elseBody = null;
        var coveredBools = new HashSet<bool>();

        foreach (var entry in entries)
        {
            var condition = entry.IsElse ? null : BindWhenConditions(entry, subject, coveredBools);
            var body = isUsedAsValue ? BindValueBranch(entry.Body) : BindStatementBody(entry.Body);
            if (condition == null)
            {
                elseBody = body;
                continue;
            }

            tests.Add((entry, condition));
            bodies.Add(body);
        }

        // A Bool subject tested against both true and false is covered whatever its
        // value, so if every earlier test fails the last entry must match: it can
        // be the else branch. Then the chain ends in an else, for expression typing
        // and for flow analysis alike.
        if (elseBody == null && tests.Count > 0 && coveredBools.Count == 2)
        {
            elseBody = bodies[^1];
            tests.RemoveAt(tests.Count - 1);
            bodies.RemoveAt(bodies.Count - 1);
        }

        BoundExpression chain;
        if (!isUsedAsValue)
        {
            chain = BuildIfChain(syntax, tests, bodies, elseBody, TypeSymbol.Unit);
        }
        else if (elseBody == null)
        {
            if (bodies.Any(b => b.Type.HasValue))
            {
                _diagnostics.Report(BindingDiagnostics.WhenExpressionMissingElse, syntax.WhenKeyword.Span);
                return new BoundErrorExpression(syntax);
            }

            chain = BuildIfChain(syntax, tests, bodies, null, TypeSymbol.Unit);
        }
        else
        {
            var (type, unified) = UnifyBranches(syntax.WhenKeyword.Span, "when", bodies.Append(elseBody).ToList());
            if (type == TypeSymbol.Error)
                return new BoundErrorExpression(syntax);

            chain = BuildIfChain(syntax, tests, unified.Take(bodies.Count).ToList(), unified[^1], type);
        }

        return subjectDeclaration == null
            ? chain
            : new BoundBlockExpression(syntax, new[] { subjectDeclaration }, chain);
    }

    /// <summary>
    /// Binds a body whose value is not used: a block, or an expression statement.
    /// </summary>
    private BoundBlockExpression BindStatementBody(SyntaxNode body) => body switch
    {
        Block block => BindStatementBranch(block),
        Expression expression => new BoundBlockExpression(expression,
            new[] { new BoundExpressionStatement(expression, BindStatementExpression(expression)) }, value: null),
        _ => throw new InvalidOperationException($"Unexpected 'when' body '{body.GetType().Name}'."),
    };

    /// <summary>
    /// Binds the conditions of an entry, joined with <c>||</c> so that they are tested
    /// in order and only until one holds.
    /// </summary>
    /// <param name="entry">The entry whose conditions to bind.</param>
    /// <param name="subject">The subject's local, or <see langword="null"/> for a subjectless <c>when</c>.</param>
    /// <param name="coveredBools">The <c>Bool</c> values earlier conditions compared the subject with.</param>
    private BoundExpression BindWhenConditions(WhenEntry entry, BoundExpression? subject, HashSet<bool> coveredBools)
    {
        BoundExpression? combined = null;
        foreach (var condition in entry.Conditions)
        {
            var bound = subject == null ? BindWhenCondition(condition) : BindSubjectCondition(condition, subject, coveredBools);
            combined = combined == null ? bound : Or(entry, combined, bound);
        }

        return combined!;
    }

    /// <summary>
    /// Binds a condition of a subjectless <c>when</c>, which must be a <c>Bool</c>.
    /// </summary>
    private BoundExpression BindWhenCondition(WhenCondition condition)
    {
        switch (condition)
        {
            case ExpressionWhenCondition e:
                return BindCondition(e.Expression);
            case InWhenCondition e:
                _diagnostics.Report(BindingDiagnostics.WhenConditionNeedsSubject, e.Span, e.IsNegated ? "!in" : "in");
                return new BoundErrorExpression(e);
            case IsWhenCondition e:
                _diagnostics.Report(BindingDiagnostics.WhenConditionNeedsSubject, e.Span, e.IsNegated ? "!is" : "is");
                return new BoundErrorExpression(e);
            default:
                throw new InvalidOperationException($"Unexpected 'when' condition '{condition.GetType().Name}'.");
        }
    }

    /// <summary>
    /// Binds a condition that tests the subject: a value it must equal by the rules
    /// of <c>==</c>, or a range it must (<c>in</c>) or must not (<c>!in</c>) lie in.
    /// </summary>
    private BoundExpression BindSubjectCondition(WhenCondition condition, BoundExpression subject, HashSet<bool> coveredBools)
    {
        switch (condition)
        {
            case ExpressionWhenCondition e:
                var value = BindExpression(e.Expression);
                if (subject.Type == TypeSymbol.Bool && value is BoundLiteralExpression { Value: bool literal } && !coveredBools.Add(literal))
                    _diagnostics.Report(BindingDiagnostics.DuplicateWhenValue, e.Span, literal ? "true" : "false");

                return BindBinaryOperator(e, BinaryOperatorKind.Equals, e.Span, "==", subject, value);

            case InWhenCondition e:
                var iterable = e.Range;
                while (iterable is ParenthesizedExpression parenthesized)
                    iterable = parenthesized.Expression;

                if (iterable is RangeExpression range)
                    return BindRangeTest(e, subject, range);

                ReportUnsupported(e.Range.Span, "An 'in' condition over anything but a range");
                return new BoundErrorExpression(e);

            case IsWhenCondition e:
                ReportUnsupported(e.Span, "A type test ('is' or '!is') in 'when'");
                return new BoundErrorExpression(e);

            default:
                throw new InvalidOperationException($"Unexpected 'when' condition '{condition.GetType().Name}'.");
        }
    }

    /// <summary>
    /// Binds <c>in range</c> or <c>!in range</c> on the subject. The bounds and the
    /// subject are compared in the subject's type if the bounds convert to it (literals
    /// adapt), otherwise in the range's element type if the subject converts to it.
    /// </summary>
    private BoundExpression BindRangeTest(InWhenCondition condition, BoundExpression subject, RangeExpression range)
    {
        var lower = BindExpression(range.Start);
        var upper = BindExpression(range.End);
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
                _diagnostics.Report(BindingDiagnostics.SubjectNotInRangeType, condition.Span, subjectType.Name, elementType.Name);
                return new BoundErrorExpression(condition);
            }

            type = elementType;
        }

        return new BoundRangeTestExpression(condition,
            BindConversion(subject, type), BindConversion(lower, type), BindConversion(upper, type),
            range.IsInclusive, condition.IsNegated);
    }

    private static BoundExpression Or(SyntaxNode syntax, BoundExpression left, BoundExpression right)
    {
        if (left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);

        var or = OperatorTable.LookupBinary(BinaryOperatorKind.Or, TypeSymbol.Bool, TypeSymbol.Bool)!;
        return new BoundBinaryExpression(syntax, left, or, right);
    }

    /// <summary>
    /// Builds <c>if c[0] { b[0] } else if c[1] { b[1] } ... else { elseBody }</c>.
    /// </summary>
    private static BoundExpression BuildIfChain(
        WhenExpression syntax,
        IReadOnlyList<(WhenEntry Entry, BoundExpression Condition)> tests,
        IReadOnlyList<BoundExpression> bodies,
        BoundExpression? elseBody,
        TypeSymbol type)
    {
        var chain = elseBody;
        for (var i = tests.Count - 1; i >= 0; i--)
            chain = new BoundIfExpression(tests[i].Entry, tests[i].Condition, bodies[i], chain, type);

        return chain ?? new BoundBlockExpression(syntax, Array.Empty<BoundStatement>(), value: null);
    }
}
