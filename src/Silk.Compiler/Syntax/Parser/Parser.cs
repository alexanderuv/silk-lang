using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Turns source code into syntax nodes, by recursive descent for declarations and Pratt parsing for expressions.
/// </summary>
internal sealed partial class Parser
{
    private readonly SourceText _source;
    private readonly TokenCursor _tokens;
    private readonly DiagnosticBag _diagnostics = new();

    /// <summary>Creates a parser. The diagnostics of <paramref name="lexer"/> become its first ones.</summary>
    public Parser(Lexer.Lexer lexer)
    {
        _source = lexer.Source;
        _tokens = new TokenCursor([.. lexer.Tokenize()]);
        _diagnostics.AddRange(lexer.Diagnostics);
        _lexerErrorStarts = [.. lexer.Diagnostics.Select(static diagnostic => diagnostic.Span.Start).Order()];
    }

    public DiagnosticBag Diagnostics => _diagnostics;

    public CompilationUnit Parse()
    {
        var unit = ParseCompilationUnit();
        return IsStructureUnknown ? new CompilationUnit(unit.Source, null, [], [], [WholeFile()], unit.EndOfFile) : unit;
    }
}
