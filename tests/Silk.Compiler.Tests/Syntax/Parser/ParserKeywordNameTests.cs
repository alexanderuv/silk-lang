using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// A hard keyword where a name is due, and other text there, gives an error that says which name was expected.
/// </summary>
public sealed class ParserKeywordNameTests
{
    [Theory]
    [InlineData("let = 3", "Expected property name")]
    [InlineData("let out", "Expected property name")]
    [InlineData("let out\nlet a = 1", "Expected property name")]
    [InlineData("let out =", "Expected property name")]
    [InlineData("let out =\nlet a = 1", "Expected property name")]
    [InlineData("let init = init(a: Int) { }", "Expected property name")]
    [InlineData("let private (P, Q) = 5", "Expected property name")]
    [InlineData("func (", "Expected function name")]
    [InlineData("func\nclass A { }", "Expected function name")]
    [InlineData("func if (a) { }", "Expected function name")]
    [InlineData("func private (a: A) F() { }", "Expected function name")]
    [InlineData("class C { func operator<(a: C): Bool = true }", "Expected function name")]
    [InlineData("class C { func operator<=(a: C): Bool = true }", "Expected function name")]
    [InlineData("class C { func subscript(a: Int): Int = a }", "Expected function name")]
    [InlineData("class C { func C.init(a: Int) { } }", "Expected identifier after '.'")]
    [InlineData("class C { func init(a: Int) { } }", "Expected function name")]
    [InlineData("class C { var A: Int\nfunc get() = 1 }", "Expected function name")]
    [InlineData("class C { var A: Int = 1\nfunc set(v) { } }", "Expected function name")]
    [InlineData("func F(ref a: Int) { }", "Expected parameter name")]
    [InlineData("func F(out Int) { }", "Expected parameter name")]
    [InlineData("func F(out) { }", "Expected parameter name")]
    [InlineData("import A as\nfunc F() { }", "Expected alias name")]
    [InlineData("import A.\nfunc F() { }", "Expected identifier after '.'")]
    [InlineData("func F() { for in a { } }", "Expected variable name")]
    [InlineData("func F() { Print(out) }", "Expected expression, got 'out'")]
    [InlineData("func F(a: out) { }", "Expected type, got 'out'")]
    [InlineData("func F(): Int = a.\nout", "Expected member name")]
    [InlineData("func F() { G(object: I<Int> { func G() { } }) }", "Expected '{' after 'object' header")]
    [InlineData("func F() { G(object: A, B<Int> { }) }", "Expected '{' after 'object' header")]
    [InlineData("func F() { G(object: Base(3) { func G() { } }) }", "Expected '{' after 'object' header")]
    public void SomethingElseThanAName_IsOneError(string source, string message)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        Assert.Equal(message, Assert.Single(parser.Diagnostics).Message);
    }
}
