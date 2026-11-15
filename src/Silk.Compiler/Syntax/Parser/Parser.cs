using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Parses Silk source code into an AST.
/// Uses recursive descent for declarations and Pratt parsing for expressions.
/// Implementation is split across <c>Parser.*.cs</c> partials by topic.
/// </summary>
/// <param name="lexer">The lexer that supplies the tokens to parse.</param>
internal sealed partial class Parser(Lexer.Lexer lexer)
{
    private readonly Lexer.Lexer _lexer = lexer;
    private readonly List<Token> _tokens = [];
    private readonly DiagnosticBag _diagnostics = new();
    private int _position;
    private int _lastReportedPosition = -1;
    private string _lastReportedMessage = "";
    private readonly List<TokenKind> _awaitedClosers = [];
    private bool _tokensInitialized;

    /// <summary>
    /// Gets the diagnostics collected during parsing.
    /// </summary>
    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>
    /// Parses the source into a compilation unit.
    /// </summary>
    public CompilationUnit Parse()
    {
        EnsureTokensInitialized();
        return ParseCompilationUnit();
    }

    /// <summary>
    /// Ensures tokens are loaded from the lexer.
    /// </summary>
    private void EnsureTokensInitialized()
    {
        if (_tokensInitialized)
            return;

        _tokens.AddRange(_lexer.Tokenize());

        _diagnostics.AddRange(_lexer.Diagnostics);
        _tokensInitialized = true;
    }

    /// <summary>
    /// Reports a parser diagnostic at the current token and returns its formatted message.
    /// </summary>
    private string ReportError(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => ReportAt(descriptor, Current.Span, args);

    /// <summary>
    /// Reports a parser diagnostic at <paramref name="span"/> about the current token, records
    /// it, and returns the message.
    /// </summary>
    private string ReportAt(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
        => ReportAbout(_position, descriptor, span, args);

    /// <summary>
    /// Reports a parser diagnostic at <paramref name="span"/> about the token at
    /// <paramref name="position"/>, records that the error belongs to that token, and returns
    /// the message. Every parser diagnostic goes through here, so <see cref="IsReportedAt"/>
    /// sees it.
    /// </summary>
    private string ReportAbout(int position, DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        _lastReportedPosition = position;
        _lastReportedMessage = _diagnostics.Report(descriptor, span, args).Message;
        return _lastReportedMessage;
    }

    /// <summary>
    /// True if the last error the parser reported belongs to the token at
    /// <paramref name="position"/>, so recovery at that token need not report it again.
    /// <see cref="_lastReportedMessage"/> then holds that error's message.
    /// </summary>
    private bool IsReportedAt(int position) => _lastReportedPosition == position;

    /// <summary>
    /// Skips the current token, reporting it as unexpected unless an error is already reported at it.
    /// </summary>
    private void SkipUnexpectedToken()
    {
        if (!IsReportedAt(_position))
            ReportError(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        SkipToken();
    }

    /// <summary>
    /// Consumes a token that recovery skips. A skipped opener awaits nothing, since no
    /// construct will take its closer, so it leaves no delimiter open.
    /// </summary>
    private Token SkipToken()
    {
        var openDelimiters = _awaitedClosers.Count;
        var token = Advance();
        CloseDelimitersAbove(openDelimiters);
        return token;
    }

    /// <summary>
    /// Ends the delimiters opened since <paramref name="openDelimiters"/> were open, after
    /// recovery skips a run of tokens that may hold unclosed openers.
    /// </summary>
    private void CloseDelimitersAbove(int openDelimiters)
    {
        if (_awaitedClosers.Count > openDelimiters)
            _awaitedClosers.RemoveRange(openDelimiters, _awaitedClosers.Count - openDelimiters);
    }

    /// <summary>
    /// Builds the error expression for a token that cannot start an expression. A closer an
    /// open delimiter awaits, or the end of the file, is left in place so the construct that
    /// opened the delimiter still finds it, and the expression is reported missing before it.
    /// Any other token is reported as unexpected and consumed. Nothing is reported at a token
    /// that already has an error.
    /// </summary>
    private ErrorExpression CreateErrorExpression()
    {
        if (IsAtEnd || IsAtAwaitedCloser())
            return MissingExpression();

        var message = IsReportedAt(_position)
            ? _lastReportedMessage
            : ReportError(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        var token = SkipToken();
        return new ErrorExpression(token.Span, message, [token]);
    }

    /// <summary>
    /// Builds a zero-width error expression at the end of the previous token for an expression
    /// the source lacks before the current token, reporting it there unless the current token
    /// already has an error. The current token is left in place, and is described as
    /// <paramref name="found"/> when given.
    /// </summary>
    private ErrorExpression MissingExpression(string? found = null)
    {
        var missing = new TextSpan(PreviousTokenEnd, 0);
        var message = IsReportedAt(_position)
            ? _lastReportedMessage
            : ReportAt(DiagnosticDescriptors.Parser.ExpectedExpression, missing, found ?? DescribeCurrent());
        return new ErrorExpression(missing, message, []);
    }

    /// <summary>
    /// True if the current token closes a delimiter other than a brace, so it cannot end
    /// the brace-delimited block or body the parser is in.
    /// </summary>
    private bool IsAtForeignCloser() => Current.Kind != TokenKind.CloseBrace && IsClosingDelimiter(Current.Kind);

    /// <summary>
    /// True if the current token is a closer that some open delimiter awaits. The delimiters
    /// are tracked as tokens are consumed, so this costs the nesting depth, not the file length.
    /// </summary>
    private bool IsAtAwaitedCloser() => IsClosingDelimiter(Current.Kind) && _awaitedClosers.Contains(Current.Kind);

    /// <summary>
    /// Tracks the delimiters a consumed token opens or closes: an opener awaits its closer,
    /// and the closer the innermost delimiter awaits ends it. A closer nothing awaits
    /// innermost is stray and changes nothing.
    /// </summary>
    private void TrackDelimiter(TokenKind kind)
    {
        if (ClosingKindOf(kind) is { } closer)
            _awaitedClosers.Add(closer);
        else if (_awaitedClosers.Count > 0 && _awaitedClosers[^1] == kind)
            _awaitedClosers.RemoveAt(_awaitedClosers.Count - 1);
    }

    /// <summary>
    /// Ends the innermost open delimiter that awaits <paramref name="closer"/>, and any opened
    /// inside it, when the construct that opened it takes its closer or gives up on it.
    /// </summary>
    private void CloseDelimiter(TokenKind closer)
    {
        var index = _awaitedClosers.LastIndexOf(closer);
        if (index >= 0)
            _awaitedClosers.RemoveRange(index, _awaitedClosers.Count - index);
    }

    /// <summary>
    /// The closer a token of <paramref name="kind"/> awaits, or null if it opens no delimiter.
    /// </summary>
    private static TokenKind? ClosingKindOf(TokenKind kind) => kind switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket or TokenKind.QuestionOpenBracket => TokenKind.CloseBracket,
        TokenKind.OpenBrace => TokenKind.CloseBrace,
        TokenKind.StringStart => TokenKind.StringEnd,
        TokenKind.InterpolationStart => TokenKind.InterpolationEnd,
        _ => null,
    };
}
