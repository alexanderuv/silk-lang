using System.Collections.Immutable;
using System.Diagnostics;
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
        {
            Debug.Assert(diagnostic.Severity == DiagnosticSeverity.Error, "One diagnostic per token assumes the lexer reports only errors.");
            if (_tokensWithDiagnostic.Add(TokenIndexAt(diagnostic.Span.Start, zeroWidthTokens: true)))
                _diagnostics.Add(diagnostic);
        }

        _tokensInitialized = true;
    }

    /// <summary>
    /// The index of the token a diagnostic at <paramref name="offset"/> belongs to: the token
    /// the offset falls in, or else the next one with width. With
    /// <paramref name="zeroWidthTokens"/>, for a lexer diagnostic, a zero-width token the lexer
    /// supplied at the offset (an unterminated string's end) owns it instead; a parser
    /// diagnostic there is for a piece missing before the next token.
    /// </summary>
    private int TokenIndexAt(int offset, bool zeroWidthTokens = false)
    {
        var (low, high) = (0, _tokens.Count - 1);
        while (low < high)
        {
            var middle = (low + high) / 2;
            var span = _tokens[middle].Span;
            if (span.End > offset || zeroWidthTokens && span.Length == 0 && span.Start == offset)
                high = middle;
            else
                low = middle + 1;
        }

        return low;
    }

    /// <summary>
    /// Reports a parser diagnostic at the current token and returns its formatted message,
    /// unless that token already has a diagnostic (see <see cref="ReportAt"/>), in which case
    /// only the message is returned.
    /// </summary>
    private string ReportError(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => ReportAt(descriptor, Current.Span, args);

    /// <summary>
    /// Reports a piece of syntax the source lacks before the current token, at the zero-width
    /// span at the end of the previous token, and returns the diagnostic's message, unless
    /// that token already has a diagnostic (see <see cref="ReportAt"/>), in which case only
    /// the message is returned.
    /// </summary>
    private string ReportMissing(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => ReportAt(descriptor, new TextSpan(PreviousTokenEnd, 0), args);

    /// <summary>
    /// Reports a diagnostic at <paramref name="span"/>, which belongs to the token its start
    /// is in (see <see cref="TokenIndexAt"/>), and returns its message. A token that already
    /// has a diagnostic gets no second one: the diagnostic is then not added, and only its
    /// message is kept, for the error node.
    /// </summary>
    private string ReportAt(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        Debug.Assert(descriptor.Severity == DiagnosticSeverity.Error, "One diagnostic per token assumes the parser reports only errors.");
        var diagnostic = new Diagnostic(descriptor, span, [], args);
        if (_tokensWithDiagnostic.Add(TokenIndexAt(span.Start)))
            _diagnostics.Add(diagnostic);
        return diagnostic.Message;
    }

    /// <summary>
    /// Reports that no expression starts at the current token and returns an error
    /// expression in its place. The token is skipped into the error as a skipped run (the
    /// token, through its closer when it is a paired opener, or a whole operator spelled by
    /// several tokens), unless it is in the expression's recovery set: the end of the file,
    /// a closer an open delimiter awaits, the start of a declaration or member, which an
    /// expression that ends early is followed by in a block, a type body or the file, or an
    /// infix or postfix operator that is not an opener, which the operator loop takes with
    /// the error as its left operand unless a new line ends the statement before it, in
    /// which case the construct around it skips it. The error then leaves the token to the
    /// construct around it: it is zero-width at the start of the token its diagnostic names.
    /// </summary>
    private ErrorExpression CreateErrorExpression(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsAtRecoverySet(static p => IsAtTopLevelDeclarationStart(p) || IsAtTypeMemberStart(p)
            || p.MatchInfixOperator() is { Parse: not null } && CloserOf(p.Current.Kind) is null))
            return new ErrorExpression(new TextSpan(Current.Span.Start, 0), ReportError(descriptor, args), []);

        var (skipped, span, message) = SkipRun(static _ => true, descriptor, args);
        return new ErrorExpression(span, message, skipped);
    }
}
