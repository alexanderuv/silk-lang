using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Error recovery. An error abandons the innermost statement, member or declaration around it, which becomes an error
/// node, and parsing goes on where the next one can start.
/// </summary>
internal sealed partial class Parser
{
    private enum RecoveryScope
    {
        Statement,

        TypeMember,

        TopLevel,
    }

    /// <summary>
    /// Abandons the construct being parsed. What catches it reports the error, because only that knows where the
    /// construct starts.
    /// </summary>
    private class AbandonedSyntaxException(Diagnostic error) : Exception(error.Message)
    {
        public Diagnostic Error { get; } = error;
    }

    /// <summary>
    /// Where the last error was. Constructs around it that fail at the same place, as at the end of the file, report
    /// nothing more.
    /// </summary>
    private int _lastErrorStart = -1;

    private readonly ImmutableArray<int> _lexerErrorStarts;

    /// <summary>
    /// Whether there is an error and the braces of the file don't match up. It is not known then what the code after it
    /// belongs to.
    /// </summary>
    private bool IsStructureUnknown => _diagnostics.HasErrors && _tokens.HasUnmatchedBrace;

    /// <summary>Creates the exception that abandons the current construct. Call sites throw it.</summary>
    private AbandonedSyntaxException Error(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => new(new Diagnostic(descriptor, Current.Span, [], args));

    /// <summary>
    /// Creates the exception that says what is due here. The last argument of the message is what was found instead.
    /// </summary>
    private AbandonedSyntaxException Expected(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => Error(descriptor, [.. args, DescribeCurrent()]);

    /// <summary>Reports an error and returns its message.</summary>
    private string Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        var error = new Diagnostic(descriptor, span, [], args);
        Report(error, span.Start);
        return error.Message;
    }

    /// <summary>
    /// Reports an error that abandons the construct at <paramref name="start"/>, unless it may only follow from another
    /// one.
    /// </summary>
    private void Report(Diagnostic error, int start)
    {
        var startOfLine = start - (_source.GetLineAndColumn(start).Column - 1);
        if (_lastErrorStart == error.Span.Start || HasLexerErrorIn(startOfLine, error.Span.Start) || IsStructureUnknown)
            return;

        _lastErrorStart = error.Span.Start;
        _diagnostics.Add(error);
    }

    private bool HasLexerErrorIn(int start, int end)
    {
        var index = _lexerErrorStarts.BinarySearch(start);
        return index >= 0 || ~index < _lexerErrorStarts.Length && _lexerErrorStarts[~index] <= end;
    }

    private Statement ParseStatementOrRecover()
    {
        var (start, nesting) = (_tokens.Position, _nesting);
        try
        {
            return ParseStatement();
        }
        catch (AbandonedSyntaxException abandoned) when (!AbandonsWholeDeclaration(abandoned))
        {
            _nesting = nesting;
            Report(abandoned.Error, _tokens.SpanFrom(start).Start);
            SkipToRecoveryPoint(start, RecoveryScope.Statement);
            return AbandonedStatement(start, abandoned.Message);
        }
    }

    /// <summary>Reports what follows a statement on its line without a <c>;</c>, and skips it.</summary>
    private ExpressionStatement SkipRestOfLine()
    {
        var (start, found) = (_tokens.Position, DescribeCurrent());
        SkipToRecoveryPoint(start, RecoveryScope.Statement);
        return AbandonedStatement(start, Report(DiagnosticDescriptors.Parser.MissingSeparator, _tokens.SpanFrom(start), found));
    }

    private ExpressionStatement AbandonedStatement(int start, string message)
        => new(new ErrorExpression(_tokens.SpanFrom(start), message, _tokens.TokensFrom(start)), null);

    private SyntaxNode ParseDeclarationOrRecover(Func<SyntaxNode> parse, RecoveryScope scope)
    {
        var (start, nesting) = (_tokens.Position, _nesting);
        try
        {
            return parse();
        }
        catch (AbandonedSyntaxException abandoned) when (scope == RecoveryScope.TopLevel || !AbandonsWholeDeclaration(abandoned))
        {
            _nesting = nesting;
            Report(abandoned.Error, _tokens.SpanFrom(start).Start);
            SkipToRecoveryPoint(start, scope);
            return ErrorNodeFrom(start, abandoned.Message);
        }
    }

    /// <summary>
    /// Whether the error abandons all of a top-level declaration. After code that nests too deeply, each line that
    /// follows would nest too deeply as well.
    /// </summary>
    private bool AbandonsWholeDeclaration(AbandonedSyntaxException error) => _tokens.HasUnmatchedBrace || error is NestingTooDeepException;

    /// <summary>
    /// Skips tokens that start no declaration or member, with one error for all. The last argument of the message is
    /// the first token.
    /// </summary>
    private ErrorNode SkipRun(RecoveryScope scope, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var (start, found) = (_tokens.Position, DescribeCurrent());
        SkipToRecoveryPoint(start, scope);
        return ErrorNodeFrom(start, Report(descriptor, _tokens.SpanFrom(start), [.. args, found]));
    }

    private ErrorNode WholeFile()
    {
        var error = _diagnostics.First(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return ErrorNodeFrom(0, error.Message);
    }

    private ErrorNode ErrorNodeFrom(int start, string message) => new(_tokens.SpanFrom(start), message, _tokens.TokensFrom(start));

    /// <summary>
    /// Goes to where another construct can start after the one at <paramref name="start"/> was abandoned. At least one
    /// token is skipped, and brackets that are closed are skipped whole.
    /// </summary>
    private void SkipToRecoveryPoint(int start, RecoveryScope scope)
    {
        var error = Math.Max(_tokens.Position, start + 1);
        // From the start again, so that a bracket which the construct opened is skipped with all that is in it.
        _tokens.ReturnTo(start);
        while (!IsAtEnd && (_tokens.Position < error || !IsAtRecoveryPoint(scope)))
            _tokens.AdvancePastBrackets();
    }

    /// <summary>
    /// Whether an abandoned construct ends before the current token: at the end of the body around it, or where another
    /// can start.
    /// </summary>
    private bool IsAtRecoveryPoint(RecoveryScope scope) => scope switch
    {
        RecoveryScope.Statement => IsAtBodyEnd || Check(TokenKind.Semicolon) || (IsAtStartOfLine() && CanStartStatement()),
        RecoveryScope.TypeMember => IsAtBodyEnd || (IsAfterSeparator() && IsAtMemberStart()),
        _ => IsAfterSeparator() && IsAtTopLevelStart(),
    };

    private bool IsAfterSeparator() => IsAtStartOfLine() || Peek(-1).Kind == TokenKind.Semicolon;

    /// <summary>
    /// Whether a statement can start here. A <c>{</c> starts none, because it more likely opens a body: a lambda that
    /// is not called would do nothing.
    /// </summary>
    private bool CanStartStatement() => !IsAtLineContinuation() && !Check(TokenKind.OpenBrace) && (CanStartExpression() || IsAtDeclarationStart());
}
