using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for Swift-style statement terminator: newline OR ';'.
/// Asymmetric continuation: an operator at the END of a line continues the
/// expression onto the next line; an operator at the START of a line does not.
/// Newlines inside '(' or '[' are suppressed.
/// </summary>
public sealed class ParserTerminatorTests
{
    private static Block ParseSingleFunctionBody(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();
        var func = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var body = Assert.IsType<BlockFunctionBody>(func.Body);
        return body.Block;
    }

    private static Silk.Compiler.Syntax.Parser ParserFor(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        return new Silk.Compiler.Syntax.Parser(lexer);
    }

    [Fact]
    public void Newline_SeparatesStatements()
    {
        var block = ParseSingleFunctionBody("""
            func F() {
              let a = 1
              let b = 2
            }
            """);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void Semicolon_SeparatesStatements_OnSameLine()
    {
        var block = ParseSingleFunctionBody("func F() { let a = 1; let b = 2 }");
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void TwoStatements_SameLine_NoSeparator_ReportsError()
    {
        var parser = ParserFor("func F() { Print(1) Print(2) }");
        parser.Parse();
        Assert.Contains(parser.Diagnostics,
            d => d.Message.Contains("Consecutive statements", StringComparison.Ordinal));
    }

    [Fact]
    public void OpenParen_OnNewLine_DoesNotContinueAsCall()
    {
        // The motivating bug: `let a = "hi"` followed by `(Print(a))` on the
        // next line was being parsed as a call on the string literal. With the
        // Swift-style rule, '(' at the start of a line does NOT continue.
        var block = ParseSingleFunctionBody("""
            func F() {
              let a = "hi"
              (Print(a))
            }
            """);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void Minus_OnNewLine_DoesNotContinueAsBinary()
    {
        // `Print(a)` followed by `-1` on the next line should be two
        // statements (a call, then a unary `-1`), not `Print(a) - 1`.
        var block = ParseSingleFunctionBody("""
            func F() {
              Print(1)
              -1
            }
            """);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void TrailingBinaryOperator_ContinuesOntoNextLine()
    {
        // Asymmetric continuation: '+' at the END of a line means the
        // expression continues. The whole `1 + 2` should parse as one
        // statement (a single binary expression).
        var block = ParseSingleFunctionBody("""
            func F() {
              let x = 1 +
                2
            }
            """);
        Assert.Single(block.Statements);
    }

    [Fact]
    public void NewlinesInsideParens_AreSuppressed()
    {
        // Multi-line argument lists must work. The newline inside (...) does
        // not terminate the expression.
        var block = ParseSingleFunctionBody("""
            func F() {
              Print(
                1
              )
            }
            """);
        Assert.Single(block.Statements);
    }

    [Fact]
    public void NewlinesInsideBrackets_AreSuppressed()
    {
        // Same for indexing: a newline inside [...] should not terminate.
        var block = ParseSingleFunctionBody("""
            func F() {
              let x = arr[
                0
              ]
            }
            """);
        Assert.Single(block.Statements);
    }
}
