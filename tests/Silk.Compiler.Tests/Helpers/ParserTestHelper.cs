using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Parses statements in the body of a function, where statements are allowed.
/// </summary>
internal static class ParserTestHelper
{
    private const string BlockOpening = "func F() {\n";

    /// <summary>
    /// The source position at which the body passed to <see cref="ParseBlock"/> starts.
    /// </summary>
    public static int BodyStart => BlockOpening.Length;

    /// <summary>
    /// Parses <paramref name="body"/> as the body of a function and returns its block.
    /// The body starts on the line after the block's <c>{</c>, at <see cref="BodyStart"/>.
    /// </summary>
    public static Block ParseBlock(string body, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{BlockOpening}{body}\n}}")));
        var unit = parser.Parse();
        diagnostics = [.. parser.Diagnostics];
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        return Assert.IsType<BlockFunctionBody>(function.Body).Block;
    }

    /// <summary>
    /// Parses <paramref name="source"/> as a single expression and reports the parser's diagnostics.
    /// </summary>
    public static Expression ParseExpression(string source, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var expression = parser.ParseExpression();
        diagnostics = [.. parser.Diagnostics];
        return expression;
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
