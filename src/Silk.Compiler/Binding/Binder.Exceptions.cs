using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>try</c>, <c>catch</c> and <c>throw</c>.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds a <c>try</c> that is a statement. One in a block that gives a value is not supported yet, because operands of the
    /// expression around the block may be on the evaluation stack, which has to be empty where a <c>try</c> starts.
    /// </summary>
    private BoundExpression BindTry(TryExpression syntax, BindingContext context, ExpressionUse use)
    {
        if (use.IsValueUsed)
        {
            BindUnsupportedExpression(syntax);
            return Reject();
        }

        if (context.IsInValue)
        {
            ReportUnsupported(syntax.TryKeyword.Span, "A 'try' in a block that gives a value");
            return Reject();
        }

        if (syntax.FinallyClause is { } last)
        {
            ReportUnsupported(last.FinallyKeyword.Span, "A 'finally' block");
            return Reject();
        }

        if (syntax.CatchClauses.FirstOrDefault(static clause => clause.Name is not null) is { } typed)
        {
            ReportUnsupported(typed.CatchKeyword.Span, "A 'catch' with a type");
            return Reject();
        }

        // The parser has reported a body without its braces, after which it may not have found the 'catch'.
        if (syntax is { CatchClauses: [], Body: { OpenBrace: not null, CloseBrace: not null } })
            _diagnostics.Report(DiagnosticDescriptors.Binder.TryWithoutHandler, syntax.TryKeyword.Span);

        var body = Settle(BindBlock(syntax.Body, context, ExpressionUse.Discarded));
        var end = EndOf(syntax.Body, context);

        // What the block tests proves nothing in a 'catch' (rule 7.15.1), and a note about an unused test from before the 'try' would be
        // wrong where the block changes the value.
        var afterThrow = context with { SmartCasts = WithoutTestsOfChangedIn(syntax.Body, context.SmartCasts, onlyUnbound: false) };
        List<BoundCatchClause> catches = [];
        foreach (var clause in syntax.CatchClauses)
        {
            catches.Add(new BoundCatchClause(clause, _core.Exception, Settle(BindBlock(clause.Body, afterThrow, ExpressionUse.Discarded))));
            end = Join(end, EndOf(clause.Body, afterThrow));
        }

        RecordEnd(syntax, end, context);
        return new BoundTryExpression(syntax, body, catches);

        // What the code would do is as unknown as what an abandoned statement does.
        BoundErrorExpression Reject() => new(syntax, BoundErrorKind.AbandonedStatement);
    }

    /// <summary>
    /// Binds a <c>throw</c> that is a statement. Its operand must convert to <c>Exception</c> (rule 6.23). One that does not has been
    /// reported, and the path ends all the same.
    /// </summary>
    private BoundExpression BindThrow(ThrowExpression syntax, BindingContext context, ExpressionUse use)
    {
        if (use.IsValueUsed)
            return BindUnsupportedExpression(syntax);

        var operand = BindExpression(syntax.Expression, context, ExpressionUse.Expecting(_core.Exception));
        if (operand.Type == TypeSymbol.Null)
        {
            ReportNotThrowable();
            return new BoundThrowExpression(syntax, new BoundErrorExpression(syntax.Expression));
        }

        return new BoundThrowExpression(syntax, BindConversion(operand, _core.Exception, ReportNotThrowable));

        void ReportNotThrowable()
        {
            var (actual, needed) = TypeNames.Of(operand.Type, _core.Exception);
            var count = _diagnostics.Count;
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.OnlyExceptionsCanBeThrown, syntax.Expression.Span, NotesOnMismatch(operand, actual, _core.Exception), actual, needed);
            MarkCausedByNull(count, operand, _core.Exception);
        }
    }
}
