using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>try</c>, <c>catch</c>, <c>finally</c> and <c>throw</c>.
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

        // The parser has reported a body without its braces, after which it may not have found the 'catch'.
        if (syntax is { CatchClauses: [], FinallyClause: null, Body: { OpenBrace: not null, CloseBrace: not null } })
            _diagnostics.Report(DiagnosticDescriptors.Binder.TryWithoutHandler, syntax.TryKeyword.Span);

        var body = Settle(BindBlock(syntax.Body, context, ExpressionUse.Discarded));
        var end = EndOf(syntax.Body, context);

        // What the block tests proves nothing in a 'catch' or 'finally' (rule 7.15.1), and a note about an unused test from before the 'try' would be
        // wrong where the block changes the value.
        var afterThrow = context with { SmartCasts = WithoutTestsOfChangedIn(syntax.Body, context.SmartCasts, onlyUnbound: false) };
        List<BoundCatchClause> catches = [];
        foreach (var clause in syntax.CatchClauses)
        {
            var bound = BindCatch(clause, afterThrow);
            ReportIfNeverRuns(clause, bound.ExceptionType, catches);
            catches.Add(bound);
            end = Join(end, EndOf(clause.Body, afterThrow));
        }

        BoundExpression? last = null;
        if (syntax.FinallyClause is { } clauseOfFinally)
        {
            var beforeFinally = afterThrow.InFinally() with
            {
                SmartCasts = syntax.CatchClauses.Aggregate(
                    afterThrow.SmartCasts, (casts, clause) => WithoutTestsOfChangedIn(clause.Body, casts, onlyUnbound: false)),
            };
            var jumps = JumpsIn(syntax, context);
            last = Settle(BindBlock(clauseOfFinally.Body, beforeFinally, ExpressionUse.Discarded));
            foreach (var (jumpsOfLoop, jump, path) in jumps)
                jumpsOfLoop[jump] = ThroughFinally(path);
            end = ThroughFinally(end);

            PathEnd ThroughFinally(PathEnd path)
                => ThenOperand(path, clauseOfFinally.Body, EndOf(clauseOfFinally.Body, beforeFinally), beforeFinally);
        }

        RecordEnd(syntax, end, context);
        return new BoundTryExpression(syntax, body, catches, last);

        // What the code would do is as unknown as what an abandoned statement does.
        BoundErrorExpression Reject() => new(syntax, BoundErrorKind.AbandonedStatement);
    }

    /// <summary>
    /// Binds a <c>catch</c>. Its variable is in a scope around that of the block, which may shadow it (rule 6.21.5).
    /// </summary>
    private BoundCatchClause BindCatch(CatchClause syntax, BindingContext context)
    {
        var type = syntax.Name is null ? _core.Exception : BindCaughtType(syntax.ExceptionType, context);
        VariableSymbol? variable = null;
        var scope = context.WithBlockScope();
        if (syntax.Name is { } name)
        {
            variable = new VariableSymbol(name.Value as string ?? "", type)
            {
                IsCatchVariable = true,
                DeclarationEnd = syntax.Body.Span.Start,
            };
            TryDeclareLocal(name, variable, scope);
        }

        // How the block ends is recorded for the context that the caller has.
        return new BoundCatchClause(syntax, type, variable, Settle(BindBlock(syntax.Body, scope, ExpressionUse.Discarded)));
    }

    /// <summary>
    /// Binds the type of a <c>catch</c>, or reports that it is not <c>Exception</c> or a class derived from it (rule 6.21.4).
    /// </summary>
    private TypeSymbol BindCaughtType(TypeSyntax? syntax, BindingContext context)
    {
        var type = BindType(syntax, context.Scope);
        if (syntax is null || type == TypeSymbol.Error || IsImplicitConversion(type, _core.Exception))
            return type;

        if (_core.FindMissingSupertype(type.NonNullable, _core.Exception) is { } missing)
        {
            ReportMissingType(syntax.Span, missing);
        }
        else
        {
            var (needed, actual) = TypeNames.Of(_core.Exception, type);
            _diagnostics.Report(DiagnosticDescriptors.Binder.CaughtTypeMustBeException, syntax.Span, needed, actual);
        }

        return TypeSymbol.Error;
    }

    /// <summary>
    /// Reports a <c>catch</c> of <paramref name="type"/> when one of the <paramref name="earlier"/> ones handles all its exceptions
    /// (rule 6.21.6).
    /// </summary>
    private void ReportIfNeverRuns(CatchClause syntax, TypeSymbol type, List<BoundCatchClause> earlier)
    {
        if (type == TypeSymbol.Error || earlier.Find(clause => _core.IsSubtype(type, clause.ExceptionType)) is not { } handler)
            return;

        var (handled, _) = TypeNames.Of(handler.ExceptionType, type);
        _diagnostics.Report(DiagnosticDescriptors.Binder.CatchNeverRuns, syntax.ExceptionType?.Span ?? syntax.CatchKeyword.Span, handled);
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/>, which never gives a value, has a <c>throw</c> without an operand. The parser has
    /// reported it, and what is meant there is not known, so nothing more is reported about the missing value.
    /// </summary>
    private static bool LacksException(SyntaxNode? syntax)
        => syntax is not null && Contains(syntax, static node => node is ThrowExpression { Expression: ErrorExpression });

    /// <summary>
    /// Binds a <c>throw</c>. Its operand must convert to <c>Exception</c> (rule 6.23). One that does not has been reported, and the path
    /// ends all the same.
    /// </summary>
    private BoundThrowExpression BindThrow(ThrowExpression syntax, BindingContext context)
    {
        var operand = BindExpression(syntax.Expression, context, ExpressionUse.Expecting(_core.Exception));
        if (operand.Type == TypeSymbol.Null)
        {
            ReportNotThrowable();
            return new BoundThrowExpression(syntax, new BoundErrorExpression(syntax.Expression));
        }

        // A new throw would replace the stack trace, which has to stay (rule 6.23.1).
        var thrown = operand is BoundCastExpression { Kind: CastKind.Known, Operand: var smartCast } ? smartCast : operand;
        if (thrown is BoundVariableExpression { Variable.IsCatchVariable: true } && thrown.Type != TypeSymbol.Error)
        {
            ReportUnsupported(syntax.Expression.Span, "Throwing the variable of a 'catch' again");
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
