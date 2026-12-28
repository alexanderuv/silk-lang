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
    // Whether the statement being bound has a 'throw' that took the jump after it as its operand. That was probably meant to be the next
    // statement, which would have left.
    private bool _hasLostStatement;

    /// <summary>
    /// Binds a <c>try</c>. Where its value is used, its type is the unification of its <c>try</c> and <c>catch</c> blocks
    /// (<see cref="UnifyBranches"/>), which are its branches (rule 5.20). The value of a <c>finally</c> block is always discarded.
    /// </summary>
    private FlexibleTry BindTry(TryExpression syntax, BindingContext context, ExpressionUse use)
    {
        // The parser has reported a body without its braces, after which it may not have found the 'catch'.
        if (syntax is { CatchClauses: [], FinallyClause: null, Body: { OpenBrace: not null, CloseBrace: not null } })
            _diagnostics.Report(DiagnosticDescriptors.Binder.TryWithoutHandler, syntax.TryKeyword.Span);

        var jumpsAround = _jumpsInTry;
        if (syntax.FinallyClause is not null)
            _jumpsInTry = [];
        var body = BindBlock(syntax.Body, context, use);
        var ends = EndsOfBranch(syntax.Body, body, context);

        // What the block tests proves nothing in a 'catch' or 'finally' (rule 7.15.1), and a note about an unused test from before the 'try' would be
        // wrong where the block changes the value.
        var afterThrow = context with { SmartCasts = WithoutTestsOfChangedIn(syntax.Body, context.SmartCasts, onlyUnbound: false) };
        List<FlexibleCatch> catches = [];
        foreach (var clause in syntax.CatchClauses)
        {
            var bound = BindCatch(clause, afterThrow, use);
            ReportIfNeverRuns(clause, bound.ExceptionType, catches);
            catches.Add(bound);
            ends = Join(ends, EndsOfBranch(clause.Body, bound.Body, afterThrow));
        }

        BoundExpression? last = null;
        if (syntax.FinallyClause is { } clauseOfFinally)
        {
            var beforeFinally = afterThrow.InFinally() with
            {
                SmartCasts = syntax.CatchClauses.Aggregate(
                    afterThrow.SmartCasts, (casts, clause) => WithoutTestsOfChangedIn(clause.Body, casts, onlyUnbound: false)),
            };
            var jumps = _jumpsInTry ?? [];
            _jumpsInTry = jumpsAround;
            last = Settle(BindBlock(clauseOfFinally.Body, beforeFinally, ExpressionUse.Discarded));
            var endOfFinally = EndOf(clauseOfFinally.Body, beforeFinally);
            Dictionary<string, List<int>>? changes = null;
            foreach (var (loop, jumpsOfLoop, jump) in jumps)
            {
                if (context.Loops.Contains(loop) && jumpsOfLoop.TryGetValue(jump, out var path))
                    jumpsOfLoop[jump] = ThroughFinally(path);
            }

            jumpsAround?.UnionWith(jumps);
            ends = ends.Select(ThroughFinally);

            PathEnd ThroughFinally(PathEnd path)
            {
                // Tests of what the block changes say nothing after it. It is searched for changes only once, however many jumps go through it.
                if (!path.SmartCasts.UnusedTests.IsEmpty)
                {
                    changes ??= FindChangesIn(clauseOfFinally.Body, onlyUnbound: false);
                    path = path with { SmartCasts = WithoutTestsOf(path.SmartCasts, changes.ContainsKey) };
                }

                return Then(path, endOfFinally, beforeFinally);
            }
        }

        RecordEnds(syntax, ends, context);
        var type = use.IsValueUsed ? UnifyBranches(syntax.TryKeyword.Span, "try", [body, .. catches.Select(static clause => clause.Body)], use) : TypeSymbol.Unit;
        return new FlexibleTry(syntax, body, catches, last, type);
    }

    /// <summary>
    /// Binds a <c>catch</c>. Its variable is in a scope around that of the block, which may shadow it (rule 6.21.5).
    /// </summary>
    private FlexibleCatch BindCatch(CatchClause syntax, BindingContext context, ExpressionUse use)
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
        return new FlexibleCatch(syntax, type, variable, BindBlock(syntax.Body, scope, use));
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
    private void ReportIfNeverRuns(CatchClause syntax, TypeSymbol type, List<FlexibleCatch> earlier)
    {
        if (type == TypeSymbol.Error || earlier.Find(clause => _core.IsSubtype(type, clause.ExceptionType)) is not { } handler)
            return;

        var (handled, _) = TypeNames.Of(handler.ExceptionType, type);
        _diagnostics.Report(DiagnosticDescriptors.Binder.CatchNeverRuns, syntax.ExceptionType?.Span ?? syntax.CatchKeyword.Span, handled);
    }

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

        // The jump in the operand would run, and the exception would be lost.
        if (operand.Type == TypeSymbol.Nothing)
        {
            _diagnostics.Report(DiagnosticDescriptors.Parser.ThrowWithoutException, syntax.ThrowKeyword.Span);
            _hasLostStatement = true;
            return new BoundThrowExpression(syntax, operand);
        }

        // It is thrown again as the exception that was caught, whatever a smart cast says about it (rule 6.23.1).
        var thrown = WithoutSmartCast(operand);
        if (thrown is BoundVariableExpression { Variable.IsCatchVariable: true })
            return new BoundThrowExpression(syntax, thrown);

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
