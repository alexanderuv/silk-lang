using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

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

    // The type of each expression in such an operand, or those that a call or cast may have that is rejected because of what it takes.
    private readonly Dictionary<Expression, IEnumerable<TypeSymbol>> _typesInOperand = [];

    // Each 'throw' found to have the next statement as its operand, which may be bound again as part of another one.
    private readonly HashSet<ThrowExpression> _throwsWithoutException = [];

    // Each 'try' whose 'catch' or 'finally' was found by the parser, but not where it belongs. That has been reported.
    private readonly HashSet<TryExpression> _triesWithMisplacedHandler = [];

    /// <summary>
    /// Finds each <c>try</c> without a <c>catch</c> or <c>finally</c> that one of <paramref name="statements"/> ends in, and that has a
    /// broken one after it, before any other <c>try</c>: one that other text separates from the <c>try</c>, or, right after it, text such as
    /// <c>cacth e: Exception {</c>.
    /// </summary>
    private void FindMisplacedHandlers(ImmutableArray<Statement> statements)
    {
        TryExpression? last = null;
        var positionOfLast = -1;
        for (var i = 0; i < statements.Length; i++)
        {
            if (statements[i] is ExpressionStatement { Expression: ErrorExpression { SkippedTokens: var skipped } })
            {
                if (last is not null && (StartsWithHandler(skipped) || (positionOfLast == i - 1 && StartsLikeHandler(skipped, i + 1))))
                {
                    _triesWithMisplacedHandler.Add(last);
                    last = null;
                }
            }
            else if (Parser.LastOperandOf(statements[i]) is TryExpression attempt)
            {
                (last, positionOfLast) = (attempt.HasHandler ? null : attempt, i);
            }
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

        // Whether a name, alone or with what a 'catch' has, comes before a '{', which may be on the next line.
        bool StartsLikeHandler(ImmutableArray<Token> tokens, int next)
        {
            TokenKind[] header = [.. tokens.Select(static token => token.Kind).TakeWhile(static kind => kind is not (TokenKind.OpenBrace or TokenKind.Equals))];
            return header is [TokenKind.Identifier] or [TokenKind.Identifier, TokenKind.Identifier] or [TokenKind.Identifier, TokenKind.Identifier, TokenKind.Colon, ..]
                && (header.Length < tokens.Length
                    ? tokens[header.Length].Kind == TokenKind.OpenBrace
                    : next < statements.Length && statements[next] is ExpressionStatement
                    {
                        Expression: LambdaExpression or ErrorExpression { SkippedTokens: [{ Kind: TokenKind.OpenBrace }, ..] },
                    });
        }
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
        var thrown = BindThrowOrStatement(syntax, context);
        _hasLostStatement |= thrown.LosesJump || (thrown.LacksException && EndOf(syntax.Expression, context).Kind == PathEndKind.Leaves);
        return thrown;
    }

    /// <summary>
    /// Binds a <c>throw</c> as <see cref="BindThrow"/> says. An operand on a later line may turn out to be the next statement.
    /// </summary>
    private BoundThrowExpression BindThrowOrStatement(ThrowExpression syntax, BindingContext context)
    {
        var operand = syntax.Expression;
        if (_throwsWithoutException.Contains(syntax))
        {
            _diagnostics.Report(DiagnosticDescriptors.Parser.ThrowWithoutException, syntax.ThrowKeyword.Span);
            return new BoundThrowExpression(syntax, BindExpression(operand, AfterLocal(), ExpressionUse.Discarded), lacksException: true);
        }

        var count = _diagnostics.Count;
        var value = BindExpression(operand, context, ExpressionUse.Expecting(_core.Exception));
        var thrown = Throw(syntax, value);

        // A trial only asks whether there are errors. Where the operand is another 'throw' without an exception, that is the mistake.
        if (!syntax.IsOperandOnLaterLine || value is BoundThrowExpression { Type: ErrorTypeSymbol } || _trialDepth > 0 || _isInOperandAsStatement
            || !_diagnostics.HasErrorsAfter(count, operand.Span))
        {
            return thrown;
        }

        var usesLocal = UsesLocal();
        if ((thrown.Type == TypeSymbol.Error && !usesLocal) || BindAsStatement(operand, value, AfterLocal(), usesLocal, count) is not var (statement, found))
            return thrown;

        _throwsWithoutException.Add(syntax);
        _diagnostics.RemoveIn(syntax.Span, count);
        _diagnostics.Report(DiagnosticDescriptors.Parser.ThrowWithoutException, syntax.ThrowKeyword.Span);
        _diagnostics.AddRange(found);
        return new BoundThrowExpression(syntax, statement, lacksException: true);

        bool UsesLocal() => context.Initialized is var (local, end) && end == syntax.Span.End
            && Contains(operand, node => node is IdentifierExpression { Name: var name } && name == local.Name);

        // The statement after a local is in its scope, and the value of the local is not.
        BindingContext AfterLocal()
        {
            if (context.Initialized is not var (local, end) || end != syntax.Span.End)
                return context;
            var after = context.WithBlockScope();
            after.Scope.TryDeclareValue(local);
            return after;
        }
    }

    /// <summary>
    /// Binds <paramref name="operand"/>, which is on a line after its <c>throw</c>, as the next statement. As the operand, it is bound to
    /// <paramref name="value"/> and has the errors after <paramref name="count"/> diagnostics. If it <paramref name="usesLocal"/> that the
    /// value before it is for, it was not meant as part of that value, even if its type is unknown or it has other errors as a statement.
    /// </summary>
    /// <returns>
    /// What it is bound to, with its own diagnostics, or <see langword="null"/> if it is meant to be thrown: because it has the same errors
    /// as a statement, or others, or because one of its results may be an exception.
    /// </returns>
    private (BoundExpression Statement, DiagnosticBag Found)? BindAsStatement(Expression operand, BoundExpression value, BindingContext context, bool usesLocal, int count)
    {
        // Only those found before are bound as statements in it as well, so that the time does not double with each 'throw' around another.
        var (diagnostics, found) = (_diagnostics, new DiagnosticBag());
        (_diagnostics, _isInOperandAsStatement) = (found, true);
        var bound = BindExpression(operand, context, ExpressionUse.Discarded);
        (_diagnostics, _isInOperandAsStatement) = (diagnostics, false);

        var (asStatement, asOperand) = (ErrorsIn(found), ErrorsIn(diagnostics.Skip(count)));
        var hasFewerErrors = usesLocal ? !asOperand.IsSubsetOf(asStatement) : asStatement.IsProperSubsetOf(asOperand);
        return hasFewerErrors && !ResultsOf(bound).Concat(ResultsOf(value)).Append(bound).Any(MayBeThrown) ? (bound, found) : null;

        HashSet<(DiagnosticDescriptor, TextSpan)> ErrorsIn(IEnumerable<Diagnostic> reported) =>
        [
            .. reported.Where(error => error.Severity == DiagnosticSeverity.Error && error.Span.Start >= operand.Span.Start && error.Span.End <= operand.Span.End)
                .Select(static error => (error.Descriptor, error.Span)),
        ];

        bool MayBeThrown(BoundExpression result) => usesLocal && result.Type == TypeSymbol.Error
            ? MayGiveException(result.Syntax as Expression)
            : MayBeException(result.Type.NonNullable);

        // The type of the local may be unknown. A call or cast that takes it is then rejected and has no type, so this looks at the types
        // that it would have.
        bool MayGiveException(Expression? rejected) => rejected switch
        {
            ParenthesizedExpression { Expression: var inner } => MayGiveException(inner),
            UnaryExpression { IsPostfix: true, Operand: var asserted } => MayGiveException(asserted),
            BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } coalesce => MayGiveException(coalesce.Left) || MayGiveException(coalesce.Right),
            not null when _typesInOperand.TryGetValue(rejected, out var types) => types.Any(type => MayBeException(type.NonNullable)),
            _ => false,
        };

        bool MayBeException(TypeSymbol type) => type.HasValue
            && (IsImplicitConversion(type, _core.Exception) || IsImplicitConversion(_core.Exception, type) || _core.FindMissingSupertype(type, _core.Exception) is not null);
    }

    /// <summary>
    /// Binds a <c>throw</c> of <paramref name="operand"/> as <see cref="BindThrow"/> says, whatever line it is on.
    /// </summary>
    private BoundThrowExpression Throw(ThrowExpression syntax, BoundExpression operand)
    {
        if (operand.Type == TypeSymbol.Null)
        {
            ReportNotThrowable();
            return new BoundThrowExpression(syntax, new BoundErrorExpression(syntax.Expression));
        }

        // The jump in the operand would run, and the exception would be lost.
        if (operand.Type == TypeSymbol.Nothing)
        {
            _diagnostics.Report(DiagnosticDescriptors.Parser.ThrowWithoutException, syntax.ThrowKeyword.Span);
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
