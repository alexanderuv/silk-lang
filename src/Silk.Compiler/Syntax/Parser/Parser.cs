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
    private readonly Dictionary<int, string> _reportedAt = [];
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

        // Lexer diagnostics keep one diagnostic per token too.
        foreach (var diagnostic in _lexer.Diagnostics)
        {
            if (_reportedAt.TryAdd(TokenIndexAt(diagnostic.Span.Start), diagnostic.Message))
                _diagnostics.Add(diagnostic);
        }
        _tokensInitialized = true;
    }

    /// <summary>
    /// Reports a parser diagnostic at the current token and returns its message.
    /// </summary>
    private string ReportError(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => ReportAt(descriptor, Current.Span, args);

    /// <summary>
    /// Reports a parser diagnostic at <paramref name="span"/> and returns its message. Every
    /// parser diagnostic goes through here, which keeps one diagnostic per token: a diagnostic
    /// belongs to the token its span starts in, or else the next token, so a missing token's
    /// belongs to the token it is missing before. When that token already has a diagnostic, from the
    /// lexer or the parser, nothing is reported and that diagnostic's message is returned.
    /// </summary>
    private string ReportAt(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        var token = TokenIndexAt(span.Start);
        if (_reportedAt.TryGetValue(token, out var message))
            return message;

        message = _diagnostics.Report(descriptor, span, args).Message;
        _reportedAt.Add(token, message);
        return message;
    }

    /// <summary>
    /// The index of the first token that ends after <paramref name="offset"/>: the token the
    /// offset falls in, or else the next one, or the end-of-file token when none does.
    /// </summary>
    private int TokenIndexAt(int offset)
    {
        int low = 0, high = _tokens.Count - 1;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (_tokens[mid].Span.End <= offset)
                low = mid + 1;
            else
                high = mid;
        }
        return low;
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
    /// open delimiter awaits, or the end of the file, is left to the construct that awaits it,
    /// and the expression is missing before it. Any other token, a stray closer included, is
    /// reported as unexpected and consumed.
    /// </summary>
    private ErrorExpression CreateErrorExpression()
    {
        if (IsAtEnd || IsAtAwaitedCloser())
            return MissingExpression();

        var message = ReportError(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        var token = SkipToken();
        return new ErrorExpression(token.Span, message, [token]);
    }

    /// <summary>
    /// Builds a zero-width error expression at the end of the previous token for an expression
    /// the source lacks before the current token, which is left in place.
    /// </summary>
    private ErrorExpression MissingExpression() =>
        MissingExpression(DiagnosticDescriptors.Parser.ExpectedExpression, DescribeCurrent());

    /// <summary>
    /// Builds a zero-width error expression at the end of the previous token, reported there
    /// with <paramref name="descriptor"/>.
    /// </summary>
    private ErrorExpression MissingExpression(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var (span, message) = ReportMissing(descriptor, args);
        return new ErrorExpression(span, message, []);
    }

    /// <summary>
    /// True if the current token is a closer that some open delimiter awaits. The delimiters
    /// are tracked as tokens are consumed, so this costs the nesting depth, not the file length.
    /// </summary>
    private bool IsAtAwaitedCloser() => IsClosingDelimiter(Current.Kind) && _awaitedClosers.Contains(Current.Kind);

    /// <summary>
    /// Tracks the delimiters a consumed token opens or closes: an opener awaits its closer,
    /// and the closer the innermost delimiter awaits ends it. Any other closer changes nothing.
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
