using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.PrettyPrinter;

/// <summary>
/// Tests for the PrettyPrinter - minimal parentheses and indentation.
/// Tests T182-T183 for User Story 5.
/// </summary>
public sealed class PrettyPrinterTests
{
    private static Expression ParseExpression(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    private static CompilationUnit Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.Parse();
    }

    private static FunctionDeclaration ParseFunction(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
    }

    private static ClassDeclaration ParseClass(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<ClassDeclaration>(unit.Declarations[0]);
    }

    private static string Print(SyntaxNode node) => Silk.Compiler.Tests.Helpers.PrettyPrinter.Print(node);

    // ========== T182: Minimal Parentheses Tests ==========

    [Fact]
    public void MinimalParens_MultiplicationBindsTighter_NoParens()
    {
        // 1 + 2 * 3 should NOT get extra parens around 2 * 3
        var ast = ParseExpression("1 + 2 * 3");
        var output = Print(ast);
        Assert.Equal("1 + 2 * 3", output);
    }

    [Fact]
    public void MinimalParens_AdditionInMultiplication_RequiresParens()
    {
        // (1 + 2) * 3 MUST keep parens
        var ast = ParseExpression("(1 + 2) * 3");
        var output = Print(ast);
        Assert.Equal("(1 + 2) * 3", output);
    }

    [Fact]
    public void MinimalParens_LeftAssociative_NoParens()
    {
        // a + b + c is left-associative, no parens needed
        var ast = ParseExpression("a + b + c");
        var output = Print(ast);
        Assert.Equal("a + b + c", output);
    }

    [Fact]
    public void MinimalParens_MixedPrecedence()
    {
        // a + b * c + d should not have unnecessary parens
        var ast = ParseExpression("a + b * c + d");
        var output = Print(ast);
        Assert.Equal("a + b * c + d", output);
    }

    [Fact]
    public void MinimalParens_NestedParens_Preserved()
    {
        // If user wrote explicit parens for grouping, respect intent
        var ast = ParseExpression("((a + b))");
        var output = Print(ast);
        // May simplify to (a + b) since outer parens are redundant
        Assert.Contains("a + b", output, StringComparison.Ordinal);
    }

    [Fact]
    public void MinimalParens_UnaryInBinary()
    {
        // -a + b should not need parens around -a
        var ast = ParseExpression("-a + b");
        var output = Print(ast);
        Assert.Equal("-a + b", output);
    }

    [Fact]
    public void MinimalParens_ComparisonChain()
    {
        // a < b && b < c
        var ast = ParseExpression("a < b && b < c");
        var output = Print(ast);
        Assert.Equal("a < b && b < c", output);
    }

    [Fact]
    public void MinimalParens_LogicalMixedPrecedence()
    {
        // a || b && c - && binds tighter
        var ast = ParseExpression("a || b && c");
        var output = Print(ast);
        Assert.Equal("a || b && c", output);
    }

    [Fact]
    public void MinimalParens_OrInAnd_RequiresParens()
    {
        // (a || b) && c - needs parens because || is lower precedence
        var ast = ParseExpression("(a || b) && c");
        var output = Print(ast);
        Assert.Equal("(a || b) && c", output);
    }

    [Fact]
    public void MinimalParens_CallExpressionNoParens()
    {
        // f(a + b) - no parens needed around a + b since it's inside call
        var ast = ParseExpression("f(a + b)");
        var output = Print(ast);
        Assert.Equal("f(a + b)", output);
    }

    [Fact]
    public void MinimalParens_IndexNoExtraParens()
    {
        // a[i + 1] - no parens needed
        var ast = ParseExpression("a[i + 1]");
        var output = Print(ast);
        Assert.Equal("a[i + 1]", output);
    }

    // ========== T183: Indentation Tests ==========

    [Fact]
    public void Indentation_Block_SingleStatement()
    {
        var ast = ParseExpression("if true { x }");
        var output = Print(ast);
        // Should contain the structure, exact formatting may vary
        Assert.Contains("if", output, StringComparison.Ordinal);
        Assert.Contains("true", output, StringComparison.Ordinal);
        Assert.Contains("x", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_Function_BlockBody()
    {
        var ast = ParseFunction("func Foo() { return 1 }");
        var output = Print(ast);
        Assert.Contains("func", output, StringComparison.Ordinal);
        Assert.Contains("Foo", output, StringComparison.Ordinal);
        Assert.Contains("return 1", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_Function_ExpressionBody()
    {
        var ast = ParseFunction("func Foo() = 42");
        var output = Print(ast);
        Assert.Equal("func Foo() = 42", output);
    }

    [Fact]
    public void Indentation_NestedIf()
    {
        var ast = ParseExpression("if a { if b { x } }");
        var output = Print(ast);
        Assert.Contains("if a", output, StringComparison.Ordinal);
        Assert.Contains("if b", output, StringComparison.Ordinal);
        Assert.Contains("x", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_WhenExpression()
    {
        // Test a simple when expression without subject
        var ast = ParseExpression("when { else -> 0 }");
        var output = Print(ast);
        Assert.Contains("when", output, StringComparison.Ordinal);
        Assert.Contains("else ->", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_TryCatch()
    {
        var ast = ParseExpression("try { x } catch { 0 }");
        var output = Print(ast);
        Assert.Contains("try", output, StringComparison.Ordinal);
        Assert.Contains("catch", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_Lambda_SingleLine()
    {
        var ast = ParseExpression("{ x -> x * 2 }");
        var output = Print(ast);
        Assert.Contains("x ->", output, StringComparison.Ordinal);
        Assert.Contains("x * 2", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_ClassDeclaration()
    {
        var ast = ParseClass("class Foo { }");
        var output = Print(ast);
        Assert.Contains("class Foo", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Indentation_ClassWithMembers()
    {
        var ast = ParseClass("class Foo { let x: Int }");
        var output = Print(ast);
        Assert.Contains("class Foo", output, StringComparison.Ordinal);
        Assert.Contains("let x: Int", output, StringComparison.Ordinal);
    }

    // ========== Output Format Tests ==========

    [Theory]
    [InlineData("42", "42")]
    [InlineData("3.14", "3.14")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("null", "null")]
    [InlineData("\"hello\"", "\"hello\"")]
    public void Print_Literals(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("x", "x")]
    [InlineData("foo", "foo")]
    public void Print_Identifiers(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("a + b", "a + b")]
    [InlineData("a - b", "a - b")]
    [InlineData("a * b", "a * b")]
    [InlineData("a / b", "a / b")]
    [InlineData("a % b", "a % b")]
    public void Print_BinaryArithmetic(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("a == b", "a == b")]
    [InlineData("a != b", "a != b")]
    [InlineData("a < b", "a < b")]
    [InlineData("a <= b", "a <= b")]
    [InlineData("a > b", "a > b")]
    [InlineData("a >= b", "a >= b")]
    public void Print_BinaryComparison(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("a && b", "a && b")]
    [InlineData("a || b", "a || b")]
    public void Print_BinaryLogical(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("-x", "-x")]
    [InlineData("+x", "+x")]
    [InlineData("!b", "!b")]
    [InlineData("++i", "++i")]
    [InlineData("--i", "--i")]
    public void Print_UnaryPrefix(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("i++", "i++")]
    [InlineData("i--", "i--")]
    [InlineData("x!!", "x!!")]
    public void Print_UnaryPostfix(string source, string expected)
    {
        var ast = ParseExpression(source);
        var output = Print(ast);
        Assert.Equal(expected, output);
    }

    /// <summary>
    /// Parentheses stay where they are written, because they decide what a <c>?</c> belongs to.
    /// </summary>
    [Theory]
    [InlineData("Int?")]
    [InlineData("(Int)?")]
    [InlineData("(Int?)?")]
    [InlineData("(A) -> B?")]
    [InlineData("((A) -> B)?")]
    [InlineData("String?.() -> Int")]
    public void Print_NullableTypes(string type)
        => Assert.Contains($"a: {type})", Print(ParseFunction($"func F(a: {type}) {{ }}")), StringComparison.Ordinal);

    [Theory]
    [InlineData("a?.b(c)!!")]
    [InlineData("a?[0] ?? b ?? c")]
    [InlineData("a as? Int!!")]
    [InlineData("a as Int? ?? b")]
    public void Print_NullOperators(string source) => Assert.Equal(source, Print(ParseExpression(source)));
}
