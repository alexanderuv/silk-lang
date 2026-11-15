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
    private bool _tokensInitialized;

    /// <summary>
    /// The indices of the tokens a diagnostic belongs to: the token it is reported at, or the
    /// token a missing piece is missing before. No token gets a second diagnostic.
    /// </summary>
    private readonly HashSet<int> _tokensWithDiagnostic = [];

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

        foreach (var diagnostic in _lexer.Diagnostics)
            _tokensWithDiagnostic.Add(TokenIndexAt(diagnostic.Span.Start));
        _diagnostics.AddRange(_lexer.Diagnostics);
        _tokensInitialized = true;
    }

    /// <summary>
    /// The index of the token a diagnostic at <paramref name="offset"/> belongs to: the token
    /// the offset falls in, or else the next one.
    /// </summary>
    private int TokenIndexAt(int offset)
    {
        var index = _tokens.FindIndex(token => token.Span.End > offset);
        return index >= 0 ? index : _tokens.Count - 1;
    }

    /// <summary>
    /// Reports a parser diagnostic at the current token and returns its formatted message.
    /// </summary>
    private string ReportError(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => Report(descriptor, Current.Span, args);

    /// <summary>
    /// Reports a piece of syntax the source lacks before the current token, at the zero-width
    /// span at the end of the previous token, and returns the diagnostic's message.
    /// </summary>
    private string ReportMissing(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => Report(descriptor, new TextSpan(PreviousTokenEnd, 0), args);

    /// <summary>
    /// Reports a diagnostic at <paramref name="span"/> that belongs to the current token, and
    /// returns its message.
    /// </summary>
    private string Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
        => Report(descriptor, span, _position, args);

    /// <summary>
    /// Reports a diagnostic at <paramref name="span"/> that belongs to the token at
    /// <paramref name="tokenIndex"/>, and returns its message. A token that already has a
    /// diagnostic gets no second one, so the message is then only formatted, for the error
    /// node to keep.
    /// </summary>
    private string Report(DiagnosticDescriptor descriptor, TextSpan span, int tokenIndex, params ReadOnlySpan<object> args)
        => _tokensWithDiagnostic.Add(tokenIndex)
            ? _diagnostics.Report(descriptor, span, args).Message
            : new Diagnostic(descriptor, span, [], args).Message;

    /// <summary>
    /// Reports that no expression starts at the current token and returns an error
    /// expression in its place. The token is skipped into the error unless it ends the file
    /// or is a closer an enclosing construct awaits, which the error leaves to its owner
    /// and spans no text.
    /// </summary>
    private ErrorExpression CreateErrorExpression(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var message = ReportError(descriptor, args);
        if (IsAtEnd || IsAtAwaitedCloser())
            return new ErrorExpression(new TextSpan(Current.Span.Start, 0), message, []);

        var token = Advance();
        return new ErrorExpression(token.Span, message, [token]);
    }
}
