using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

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
    /// Gets the diagnostics collected during parsing.
    /// </summary>
    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>
    /// Parses the source into a compilation unit.
    /// </summary>
    public CompilationUnit Parse()
    {
        EnsureTokensInitialized();
        var unit = ParseCompilationUnit();
        return IsStructureUnknown ? new CompilationUnit(unit.Source, null, [], [], [WholeFile()], unit.EndOfFile) : unit;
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
        _lexerErrorStarts = [.. _lexer.Diagnostics.Select(static diagnostic => diagnostic.Span.Start).Order()];
        _tokensInitialized = true;
    }
}
