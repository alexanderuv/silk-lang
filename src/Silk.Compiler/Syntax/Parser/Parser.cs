using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Parses Silk source code into an AST.
/// Uses recursive descent for declarations and Pratt parsing for expressions.
/// Implementation is split across <c>Parser.*.cs</c> partials by topic.
/// </summary>
public sealed partial class Parser
{
    private readonly Lexer.Lexer _lexer;
    private readonly List<Token> _tokens = new();
    private readonly DiagnosticBag _diagnostics = new();
    private int _position;
    private bool _tokensInitialized;

    /// <summary>
    /// Creates a new parser for the given lexer.
    /// </summary>
    public Parser(Lexer.Lexer lexer)
    {
        _lexer = lexer;
    }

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

        foreach (var token in _lexer.Tokenize())
        {
            _tokens.Add(token);
        }

        _diagnostics.AddRange(_lexer.Diagnostics);
        _tokensInitialized = true;
    }

    private static readonly DiagnosticDescriptor SyntaxErrorDescriptor = new(
        "SILK1001", "Syntax error", "{0}", DiagnosticSeverity.Error);

    private void ReportError(string message)
    {
        _diagnostics.Report(SyntaxErrorDescriptor, Current.Span, message);
    }

    private ErrorExpression CreateErrorExpression(string message)
    {
        ReportError(message);
        var token = Advance();
        return new ErrorExpression(token.Span, message, ImmutableArray.Create(token));
    }
}
