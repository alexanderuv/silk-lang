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

        if (syntax.Subject != null)
        {
            ReportUnsupported(syntax.Subject.Span, "'when' with a subject");
            return new BoundErrorExpression(syntax);
        }

        var tests = new List<(WhenEntry Entry, BoundExpression Condition)>();
        var bodies = new List<BoundExpression>();
        BoundExpression? elseBody = null;

        foreach (var entry in entries)
        {
            var condition = entry.IsElse ? null : BindWhenConditions(entry);
            var body = isUsedAsValue ? BindValueBranch(entry.Body) : BindStatementBody(entry.Body);
            if (condition == null)
            {
                elseBody = body;
                continue;
            }

            tests.Add((entry, condition));
            bodies.Add(body);
        }

        if (!isUsedAsValue)
            return BuildIfChain(syntax, tests, bodies, elseBody, TypeSymbol.Unit);

        if (elseBody == null)
        {
            if (bodies.Any(b => b.Type.HasValue))
            {
                _diagnostics.Report(BindingDiagnostics.WhenExpressionMissingElse, syntax.WhenKeyword.Span);
                return new BoundErrorExpression(syntax);
            }

            return BuildIfChain(syntax, tests, bodies, null, TypeSymbol.Unit);
        }

        var (type, unified) = UnifyBranches(syntax.WhenKeyword.Span, "when", bodies.Append(elseBody).ToList());
        return type == TypeSymbol.Error
            ? new BoundErrorExpression(syntax)
            : BuildIfChain(syntax, tests, unified.Take(bodies.Count).ToList(), unified[^1], type);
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
    private BoundExpression BindWhenConditions(WhenEntry entry)
    {
        BoundExpression? combined = null;
        foreach (var condition in entry.Conditions)
        {
            var bound = BindWhenCondition(condition);
            combined = combined == null ? bound : Or(entry, combined, bound);
        }

        return combined!;
    }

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
