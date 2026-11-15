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
    /// Reports a parser diagnostic at <paramref name="span"/>, records that an error was
    /// reported while the parser stood at the current token, and returns the message.
    /// Every parser diagnostic goes through here, so <see cref="IsReportedAt"/> sees it.
    /// </summary>
    private string ReportAt(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        _lastReportedPosition = _position;
        return _diagnostics.Report(descriptor, span, args).Message;
    }

    /// <summary>
    /// Formats the message <paramref name="descriptor"/> would report, without reporting it.
    /// </summary>
    private static string FormatMessage(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => new Diagnostic(descriptor, default, [], args).Message;

    /// <summary>
    /// True if the last error the parser reported was reported while it stood at the token
    /// at <paramref name="position"/>, so recovery at that token need not report it again.
    /// </summary>
    private bool IsReportedAt(int position) => _lastReportedPosition == position;

    /// <summary>
    /// Skips the current token, reporting it as unexpected unless an error is already reported at it.
    /// </summary>
    private void SkipUnexpectedToken()
    {
        if (!IsReportedAt(_position))
            ReportError(DiagnosticDescriptors.Parser.UnexpectedToken, Current.Kind);
        Advance();
    }

    /// <summary>
    /// Reports the current token where an expression is required, unless an error is already
    /// reported at it, and builds the error expression. The token is consumed unless it ends
    /// the file or closes a delimiter an enclosing construct has opened, so that construct
    /// still finds it.
    /// </summary>
    private ErrorExpression CreateErrorExpression(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var message = IsReportedAt(_position) ? FormatMessage(descriptor, args) : ReportError(descriptor, args);
        if (IsAtEnd || IsAtAwaitedCloser())
            return new ErrorExpression(new TextSpan(PreviousTokenEnd, 0), message, []);

        var token = Advance();
        return new ErrorExpression(token.Span, message, [token]);
    }

    /// <summary>
    /// True if the current token closes a delimiter other than a brace, so it cannot end
    /// the brace-delimited block or body the parser is in.
    /// </summary>
    private bool IsAtForeignCloser() => Current.Kind != TokenKind.CloseBrace && IsClosingDelimiter(Current.Kind);

    /// <summary>
    /// True if the current token closes a delimiter that is open at this point: more of its
    /// openers than its closers come before it. A closer nothing opened is stray, and recovery
    /// may consume it.
    /// </summary>
    private bool IsAtAwaitedCloser()
    {
        var kind = Current.Kind;
        if (!IsClosingDelimiter(kind))
            return false;

        var depth = 0;
        for (var i = 0; i < _position; i++)
        {
            var before = _tokens[i].Kind;
            if (before == kind)
                depth--;
            else if (Opens(before, kind))
                depth++;
        }
        return depth > 0;

        static bool Opens(TokenKind opener, TokenKind closer) => (opener, closer) switch
        {
            (TokenKind.OpenParen, TokenKind.CloseParen) => true,
            (TokenKind.OpenBracket or TokenKind.QuestionOpenBracket, TokenKind.CloseBracket) => true,
            (TokenKind.OpenBrace, TokenKind.CloseBrace) => true,
            (TokenKind.StringStart, TokenKind.StringEnd) => true,
            (TokenKind.InterpolationStart, TokenKind.InterpolationEnd) => true,
            _ => false,
        };
    }
}
