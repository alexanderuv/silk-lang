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
    {
        _lastReportedPosition = _position;
        return _diagnostics.Report(descriptor, Current.Span, args).Message;
    }

    /// <summary>
    /// True if <see cref="ReportError"/> has already reported an error at the token at
    /// <paramref name="position"/>, so skipping that token need not report it again.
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
    /// Reports the current token where an expression is required and builds the error
    /// expression. The token is consumed unless it closes an enclosing construct or ends
    /// the file, so that construct still finds it.
    /// </summary>
    private ErrorExpression CreateErrorExpression(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var message = ReportError(descriptor, args);
        if (IsAtEnd || IsClosingDelimiter(Current.Kind))
            return new ErrorExpression(new TextSpan(PreviousTokenEnd, 0), message, []);

        var token = Advance();
        return new ErrorExpression(token.Span, message, [token]);
    }
}
