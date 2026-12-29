using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Parses Silk source code into an AST.
/// Uses recursive descent for declarations and Pratt parsing for expressions.
/// Implementation is split across <c>Parser.*.cs</c> partials by topic.
/// </summary>
internal sealed partial class Parser
{
    private readonly SourceText _source;
    private readonly TokenCursor _tokens;
    private readonly DiagnosticBag _diagnostics = new();

    /// <summary>
    /// Creates a parser of the source of <paramref name="lexer"/>, whose diagnostics become the first of the parser.
    /// </summary>
    public Parser(Lexer.Lexer lexer)
    {
        _source = lexer.Source;
        _tokens = new TokenCursor([.. lexer.Tokenize()]);
        _diagnostics.AddRange(lexer.Diagnostics);
        _lexerErrorStarts = [.. lexer.Diagnostics.Select(static diagnostic => diagnostic.Span.Start).Order()];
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
        var unit = ParseCompilationUnit();
        return IsStructureUnknown ? new CompilationUnit(unit.Source, null, [], [], [WholeFile()], unit.EndOfFile) : unit;
    }
}
