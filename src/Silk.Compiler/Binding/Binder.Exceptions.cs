using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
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

    // Whether an operand of a 'throw' is being bound as the statement that it may be meant as.
    private bool _isInOperandAsStatement;

    // Each 'try' whose 'catch' or 'finally' was found by the parser, but not where it belongs. That has been reported.
    private readonly HashSet<TryExpression> _triesWithMisplacedHandler = [];

    /// <summary>
    /// Finds each <c>try</c> without a <c>catch</c> or <c>finally</c> that one of <paramref name="statements"/> ends in, and that has a
    /// broken one after it: one that other text separates from the <c>try</c>, or, right after it, text such as
    /// <c>cacth e: Exception {</c>.
    /// </summary>
    private void FindMisplacedHandlers(ImmutableArray<Statement> statements)
    {
        TryExpression? last = null;
        var isNext = false;
        foreach (var statement in statements)
        {
            if (statement is ExpressionStatement { Expression: ErrorExpression { SkippedTokens: var skipped } })
            {
                if (last is not null && (StartsWithHandler(skipped) || (isNext && StartsLikeHandler(skipped))))
                {
                    _triesWithMisplacedHandler.Add(last);
                    last = null;
                }
            }
            else if (Parser.LastOperandOf(statement) is TryExpression { HasHandler: false } attempt)
            {
                (last, isNext) = (attempt, true);
                continue;
            }

            isNext = false;
        }

        // Whether the first of these keywords outside braces is no 'try', as in 'Print(1) catch { }'.
        static bool StartsWithHandler(ImmutableArray<Token> tokens)
        {
            var depth = 0;
            foreach (var token in tokens)
            {
                if (token.Kind == TokenKind.OpenBrace)
                    depth++;
                else if (token.Kind == TokenKind.CloseBrace)
                    depth--;
                else if (depth == 0 && token.Kind is TokenKind.TryKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword)
                    return token.Kind != TokenKind.TryKeyword;
            }

            return false;
        }

        static bool StartsLikeHandler(ImmutableArray<Token> tokens) => tokens is [{ Kind: TokenKind.Identifier }, { Kind: TokenKind.OpenBrace }, ..]
            or [{ Kind: TokenKind.Identifier }, { Kind: TokenKind.Identifier }, { Kind: TokenKind.Colon or TokenKind.OpenBrace }, ..];
    }

    /// <summary>
    /// Binds a <c>try</c>. Where its value is used, its type is the unification of its <c>try</c> and <c>catch</c> blocks
    /// (<see cref="UnifyBranches"/>), which are its branches (rule 5.20). The value of a <c>finally</c> block is always discarded.
    /// </summary>
    private FlexibleTry BindTry(TryExpression syntax, BindingContext context, ExpressionUse use)
    {
        // The parser has reported a body without its braces, after which it may not have found the 'catch'.
        if (syntax is { HasHandler: false, Body: { OpenBrace: not null, CloseBrace: not null } } && !_triesWithMisplacedHandler.Contains(syntax))
            _diagnostics.Report(DiagnosticDescriptors.Binder.TryWithoutHandler, syntax.TryKeyword.Span);

        // The parts of a 'try' are searched after it has been bound, so those in each other would each be searched again.
        SearchForChanges(syntax);

        var jumpsAround = _jumpsInTry;
        HashSet<(LoopTarget Loop, Dictionary<SyntaxNode, PathEnd> JumpsOfLoop, SyntaxNode Jump)> jumps = [];
        if (syntax.FinallyClause is not null)
            _jumpsInTry = jumps;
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
            _jumpsInTry = jumpsAround;
            last = Settle(BindBlock(clauseOfFinally.Body, beforeFinally, ExpressionUse.Discarded));
            var endOfFinally = EndOf(clauseOfFinally.Body, beforeFinally);
            foreach (var jump in jumps.Where(jump => context.Loops.Contains(jump.Loop)))
            {
                if (jump.JumpsOfLoop.TryGetValue(jump.Jump, out var path))
                    jump.JumpsOfLoop[jump.Jump] = ThroughFinally(path);
                jumpsAround?.Add(jump);
            }

            ends = ends.Select(ThroughFinally);

            PathEnd ThroughFinally(PathEnd path) => ThenOperand(path, clauseOfFinally.Body, endOfFinally, beforeFinally);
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
        var count = _diagnostics.Count;
        var thrown = BindThrown(syntax, context);
        var operand = syntax.Expression;

        // A trial only asks whether there are errors.
        if (!syntax.IsOperandOnLaterLine || thrown.Type == TypeSymbol.Error || _trialDepth > 0 || _isInOperandAsStatement
            || !_diagnostics.HasErrorsAfter(count, operand.Span) || BindAsStatement(operand, context, count) is not var (statement, found))
        {
            return thrown;
        }

        _diagnostics.RemoveIn(operand.Span, count);
        _diagnostics.Report(DiagnosticDescriptors.Parser.ThrowWithoutException, syntax.ThrowKeyword.Span);
        _diagnostics.AddRange(found);
        return new BoundThrowExpression(syntax, statement, lacksException: true);
    }

    /// <summary>
    /// Binds <paramref name="operand"/>, which is on a line after its <c>throw</c> and has the errors after <paramref name="count"/> diagnostics
    /// as its operand, as the next statement.
    /// </summary>
    /// <returns>
    /// What it is bound to, with its own diagnostics, or <see langword="null"/> if it is meant to be thrown: because it has the same errors
    /// as a statement, or because one of its results is an exception, though it may be null.
    /// </returns>
    private (BoundExpression Statement, DiagnosticBag Found)? BindAsStatement(Expression operand, BindingContext context, int count)
    {
        // No operand in it is bound as a statement as well, so that the time does not double with each 'throw' around another.
        var (diagnostics, found) = (_diagnostics, new DiagnosticBag());
        (_diagnostics, _isInOperandAsStatement) = (found, true);
        var bound = BindExpression(operand, context, ExpressionUse.Discarded);
        (_diagnostics, _isInOperandAsStatement) = (diagnostics, false);

        var ownErrors = found.Select(static error => (error.Descriptor, error.Span)).ToHashSet();
        var isCausedByThrow = diagnostics.Skip(count).Any(error => error.Severity == DiagnosticSeverity.Error
            && error.Span.Start >= operand.Span.Start && error.Span.End <= operand.Span.End && !ownErrors.Contains((error.Descriptor, error.Span)));
        return !isCausedByThrow || ResultsOf(bound).Any(result => MayBeException(result.Type.NonNullable)) ? null : (bound, found);

        bool MayBeException(TypeSymbol type)
            => type.HasValue && (IsImplicitConversion(type, _core.Exception) || _core.FindMissingSupertype(type, _core.Exception) is not null);
    }

    /// <summary>
    /// Binds a <c>throw</c> as <see cref="BindThrow"/> says, whatever line its operand is on.
    /// </summary>
    private BoundThrowExpression BindThrown(ThrowExpression syntax, BindingContext context)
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
