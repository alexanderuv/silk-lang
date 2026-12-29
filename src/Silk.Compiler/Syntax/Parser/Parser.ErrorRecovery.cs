using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Error recovery. An error anywhere in a statement, a member or a declaration abandons the innermost one of them (<see cref="Error"/>),
/// which becomes an error node. Parsing goes on where the next one can start
/// (<see cref="SkipToRecoveryPoint"/>). What the abandoned text was meant to be is never worked out. Where the braces of the file do not match
/// up, the first error is the only one, and the whole file is one error node (<see cref="IsStructureUnknown"/>).
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// What the parser recovers at, which decides where the next one can start.
    /// </summary>
    private enum RecoveryScope
    {
        /// <summary>A statement in a block.</summary>
        Statement,

        /// <summary>A member in the body of a type.</summary>
        TypeMember,

        /// <summary>A declaration, namespace directive or import.</summary>
        TopLevel,
    }

    /// <summary>
    /// Abandons the construct being parsed. What catches it reports <paramref name="error"/>, because only that knows where the construct starts.
    /// </summary>
    private class AbandonedSyntaxException(Diagnostic error) : Exception(error.Message)
    {
        public Diagnostic Error { get; } = error;
    }

    /// <summary>
    /// The start of the last error of the parser, so that a construct that is abandoned where one in it already failed, such as each body that
    /// the end of the file leaves open, reports nothing more there.
    /// </summary>
    private int _lastErrorStart = -1;

    /// <summary>
    /// Where the lexer found an error, in source order.
    /// </summary>
    private ImmutableArray<int> _lexerErrorStarts = [];

    /// <summary>
    /// Whether the file has an error and its braces do not match up. What the code after the error belongs to is not known then.
    /// </summary>
    private bool IsStructureUnknown => _diagnostics.HasErrors && Brackets.HasUnmatchedBrace;

    /// <summary>
    /// Returns the exception that abandons the statement or declaration around the current token, with <paramref name="descriptor"/> as its
    /// error. Call sites throw it.
    /// </summary>
    private AbandonedSyntaxException Error(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => new(new Diagnostic(descriptor, Current.Span, [], args));

    /// <summary>
    /// Returns the exception that abandons the statement or declaration around the current token, because something else is due there.
    /// <paramref name="descriptor"/> takes what was found as its last argument, after <paramref name="args"/>.
    /// </summary>
    private AbandonedSyntaxException Expected(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => Error(descriptor, [.. args, DescribeCurrent()]);

    /// <summary>
    /// Reports an error at <paramref name="span"/>, which is all of the text that is broken, and returns its formatted message.
    /// </summary>
    private string Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        var error = new Diagnostic(descriptor, span, [], args);
        Report(error, span.Start);
        return error.Message;
    }

    /// <summary>
    /// Reports <paramref name="error"/>, which abandons the construct that starts at <paramref name="start"/>, unless it may follow from
    /// another one: from one at the same place, from one of the lexer in the construct or before it on its line, or from any if the
    /// structure of the file is unknown.
    /// </summary>
    private void Report(Diagnostic error, int start)
    {
        var startOfLine = start - (_lexer.Source.GetLineAndColumn(start).Column - 1);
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

    /// <summary>
    /// Parses a statement, or abandons it on its first error.
    /// </summary>
    private Statement ParseStatementOrRecover()
    {
        var (start, nesting) = (_position, _nesting);
        try
        {
            return ParseStatement();
        }
        catch (AbandonedSyntaxException abandoned) when (!AbandonsWholeDeclaration(abandoned))
        {
            _nesting = nesting;
            Report(abandoned.Error, _tokens[start].Span.Start);
            SkipToRecoveryPoint(start, RecoveryScope.Statement);
            return AbandonedStatement(start, abandoned.Message);
        }
    }

    /// <summary>
    /// Reports what follows a statement on its line without a <c>;</c>, and skips it.
    /// </summary>
    private ExpressionStatement SkipRestOfLine()
    {
        var (start, found) = (_position, DescribeCurrent());
        SkipToRecoveryPoint(start, RecoveryScope.Statement);
        return AbandonedStatement(start, Report(DiagnosticDescriptors.Parser.MissingSeparator, SpanFrom(start), found));
    }

    private ExpressionStatement AbandonedStatement(int start, string message)
        => new(new ErrorExpression(SpanFrom(start), message, TokensFrom(start)), null);

    /// <summary>
    /// Parses a declaration or type member with <paramref name="parse"/>, or abandons it on its first error.
    /// </summary>
    private SyntaxNode ParseDeclarationOrRecover(Func<SyntaxNode> parse, RecoveryScope scope)
    {
        var (start, nesting) = (_position, _nesting);
        try
        {
            return parse();
        }
        catch (AbandonedSyntaxException abandoned) when (scope == RecoveryScope.TopLevel || !AbandonsWholeDeclaration(abandoned))
        {
            _nesting = nesting;
            Report(abandoned.Error, _tokens[start].Span.Start);
            SkipToRecoveryPoint(start, scope);
            return ErrorNodeFrom(start, abandoned.Message);
        }
    }

    /// <summary>
    /// Whether <paramref name="error"/> abandons the whole declaration at the top level: nothing in it can be placed if the structure of the
    /// file is unknown, and after code that nests too deeply, each line that follows would nest too deeply as well.
    /// </summary>
    private bool AbandonsWholeDeclaration(AbandonedSyntaxException error) => Brackets.HasUnmatchedBrace || error is NestingTooDeepException;

    /// <summary>
    /// Skips a run of tokens that starts no declaration or member, as one error node with
    /// one diagnostic over the run, which takes its first token as the last argument, after <paramref name="args"/>.
    /// </summary>
    private ErrorNode SkipRun(RecoveryScope scope, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var (start, found) = (_position, DescribeCurrent());
        SkipToRecoveryPoint(start, scope);
        return ErrorNodeFrom(start, Report(descriptor, SpanFrom(start), [.. args, found]));
    }

    private ErrorNode WholeFile()
    {
        var error = _diagnostics.First(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return new ErrorNode(TextSpan.FromBounds(_tokens[0].Span.Start, _tokens[^2].Span.End), error.Message, [.. _tokens.SkipLast(1)]);
    }

    private ErrorNode ErrorNodeFrom(int start, string message) => new(SpanFrom(start), message, TokensFrom(start));

    /// <summary>
    /// Skips from the current token, where the construct that starts at token <paramref name="start"/> was abandoned, to the next one
    /// where another can start (<see cref="IsAtRecoveryPoint(RecoveryScope)"/>), outside any brackets that the construct opens and that are closed.
    /// At least one token is skipped if the construct has none yet.
    /// </summary>
    private void SkipToRecoveryPoint(int start, RecoveryScope scope)
    {
        var error = Math.Max(_position, start + 1);
        for (_position = start; !IsAtEnd && (_position < error || !IsAtRecoveryPoint(scope)); _position = Brackets.After(_position))
        {
        }
    }

    /// <summary>
    /// Whether an abandoned construct in <paramref name="scope"/> ends before the current token: at the end of the body around it, or
    /// where the next line, or the text after a <c>;</c>, can start another. No <c>}</c> ends the top level.
    /// </summary>
    private bool IsAtRecoveryPoint(RecoveryScope scope) => scope switch
    {
        RecoveryScope.Statement => IsAtBodyEnd || Check(TokenKind.Semicolon) || (IsAtStartOfLine() && CanStartStatement()),
        RecoveryScope.TypeMember => IsAtBodyEnd || (IsAfterSeparator() && IsAtMemberStart()),
        _ => IsAfterSeparator() && (Current.Kind is TokenKind.NamespaceKeyword or TokenKind.ImportKeyword || IsAtTopLevelDeclarationStart()),
    };

    private bool IsAfterSeparator() => IsAtStartOfLine() || Peek(-1).Kind == TokenKind.Semicolon;

    /// <summary>
    /// Whether the current token can start a statement, and does not continue the one on the line before it. A <c>{</c> continues it: it
    /// opens the body, and a lambda that is not called would do nothing.
    /// </summary>
    private bool CanStartStatement() => !IsAtLineContinuation() && !Check(TokenKind.OpenBrace) && (CanStartExpression() || IsAtDeclarationStart());

    /// <summary>
    /// The span of the tokens from token <paramref name="start"/> to the current one, or an
    /// empty span at the current token when there are none.
    /// </summary>
    private TextSpan SpanFrom(int start) => _position > start
        ? TextSpan.FromBounds(_tokens[start].Span.Start, _tokens[_position - 1].Span.End)
        : new TextSpan(Current.Span.Start, 0);

    private ImmutableArray<Token> TokensFrom(int start) => [.. _tokens.GetRange(start, _position - start)];
}
