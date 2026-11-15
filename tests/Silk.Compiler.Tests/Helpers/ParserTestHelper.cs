using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Parses statements in the body of a function, where statements are allowed.
/// </summary>
internal static class ParserTestHelper
{
    /// <summary>
    /// Parses <paramref name="body"/> as the body of a function and returns its block.
    /// The body starts on the line after the block's <c>{</c>.
    /// </summary>
    public static Block ParseBlock(string body, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"func F() {{\n{body}\n}}")));
        var unit = parser.Parse();
        diagnostics = [.. parser.Diagnostics];
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        return Assert.IsType<BlockFunctionBody>(function.Body).Block;
    }

    /// <summary>
    /// Parses <paramref name="source"/> as the only statement of a function body,
    /// asserting it parses without diagnostics.
    /// </summary>
    public static Statement ParseStatement(string source)
    {
        var block = ParseBlock(source, out var diagnostics);
        Assert.Empty(diagnostics);
        return Assert.Single(block.Statements);
    }
}
