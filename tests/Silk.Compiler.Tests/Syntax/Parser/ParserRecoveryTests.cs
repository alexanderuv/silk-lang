using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Where parsing goes on after a mistake, and what becomes of the code that has it.
/// </summary>
public sealed class ParserRecoveryTests
{
    private static (CompilationUnit Unit, SourceText Text, DiagnosticBag Diagnostics) Parse(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return (unit, text, parser.Diagnostics);
    }

    private static CompilationUnit ParseWithOneError(string source, out SourceText text)
    {
        (var unit, text, var diagnostics) = Parse(source);
        Assert.Single(diagnostics);
        return unit;
    }

    /// <summary>
    /// The text of each of <paramref name="nodes"/>, after a <c>!</c> for one that was abandoned.
    /// </summary>
    private static IEnumerable<string> TextsOf(IEnumerable<SyntaxNode> nodes, SourceText text)
        => nodes.Select(node => (node is ErrorNode or ExpressionStatement { Expression: ErrorExpression } ? "!" : "") + text.GetText(node.Span));

    /// <summary>
    /// A statement ends before the next line that can start one, a <c>;</c> or the <c>}</c> around it. Brackets that are closed are passed over.
    /// </summary>
    [Theory]
    [InlineData("let x =\nlet y = 1", "!let x =", "let y = 1")]
    [InlineData("G(1 2)\nH()", "!G(1 2)", "H()")]
    [InlineData("G(1 2); H()", "!G(1 2)", "H()")]
    [InlineData("G(1 2)", "!G(1 2)")]
    [InlineData("G(1 2, {\nlet y = 1\n})\nH()", "!G(1 2, {\nlet y = 1\n})", "H()")]
    [InlineData("let x Int = 5\nH()", "let x", "!Int = 5", "H()")]
    [InlineData("if a b {\nG()\n}\nH()", "!if a b {\nG()\n}", "H()")]
    [InlineData("if a {\nG(1 2)\n}\nH()", "if a {\nG(1 2)\n}", "H()")]
    [InlineData("if a return\nH()", "!if a return", "H()")]
    [InlineData("for i 0..3 {\nG()\n}\nH()", "!for i 0..3 {\nG()\n}", "H()")]
    [InlineData("return +\nlet y = 1", "!return +", "let y = 1")]
    [InlineData("G(1 2)\n.F()\nH()", "!G(1 2)\n.F()", "H()")]
    [InlineData("if F(1 2) {\n}\nelse {\n}\nH()", "!if F(1 2) {\n}\nelse {\n}", "H()")]
    [InlineData("try\n{\n}\ncatch (E e)\n{\nG()\n}\nfinally\n{\n}\nH()", "!try\n{\n}\ncatch (E e)\n{\nG()\n}\nfinally\n{\n}", "H()")]
    [InlineData(")\nH()", "!)", "H()")]
    [InlineData("let class = 1\nH()", "!let class = 1", "H()")]
    public void MistakeInAStatement_GoesOnAtTheNext(string statements, params string[] expected)
    {
        var unit = ParseWithOneError($"func Main() {{\n{statements}\n}}\nfunc F() {{ }}", out var text);

        Assert.Equal(2, unit.Declarations.Length);
        var block = Assert.IsType<BlockFunctionBody>(Assert.IsType<FunctionDeclaration>(unit.Declarations[0]).Body).Block;
        Assert.Equal(expected, TextsOf(block.Statements, text));
    }

    /// <summary>
    /// A member ends before the next line that starts one, whatever is in between, or before the <c>}</c> of the type.
    /// </summary>
    [Theory]
    [InlineData("statik func F() { }\nfunc G() { }", "!statik func F() { }", "func G() { }")]
    [InlineData("func F( { }\nfunc G() { }", "!func F( { }", "func G() { }")]
    [InlineData("func F() { let }\nfunc G() { }", "func F() { let }", "func G() { }")]
    [InlineData("func F(a Int) {\nlet x = 1\nreturn x\n}\nfunc G() { }", "!func F(a Int) {\nlet x = 1\nreturn x\n}", "func G() { }")]
    [InlineData("constructor(n: Int) {\nP = n\n}\nprivate init() { }", "!constructor(n: Int) {\nP = n\n}", "private init() { }")]
    [InlineData("foo\nbar\nlet X: Int = 1", "!foo\nbar", "let X: Int = 1")]
    [InlineData("let X: Int = ; func G() { }", "!let X: Int = ;", "func G() { }")]
    [InlineData("let X: Int =", "!let X: Int =")]
    [InlineData("class D(a Int) {\nfunc G() { }\n}\nclass E { }", "!class D(a Int) {\nfunc G() { }\n}", "class E { }")]
    public void MistakeInAMember_GoesOnAtTheNext(string members, params string[] expected)
    {
        foreach (var type in new[] { "class C", "struct C" })
        {
            var unit = ParseWithOneError($"{type} {{\n{members}\n}}\nfunc F() {{ }}", out var text);

            Assert.Equal(2, unit.Declarations.Length);
            Assert.Equal(expected, TextsOf(Assert.IsAssignableFrom<TypeDeclaration>(unit.Declarations[0]).Members, text));
        }
    }

    [Theory]
    [InlineData("overide func F() { }\nfunc G() { }", "!overide func F() { }", "func G() { }")]
    [InlineData("func F(a Int) {\nlet x = 1\n}\nlet Y: Int = 1", "!func F(a Int) {\nlet x = 1\n}", "let Y: Int = 1")]
    [InlineData("class C(let X Int) {\nfunc F() { }\n}\nclass D { }", "!class C(let X Int) {\nfunc F() { }\n}", "class D { }")]
    [InlineData("import System.\nfunc G() { }", "!import System.", "func G() { }")]
    [InlineData("x = 1\ny = 2\nfunc G() { }", "!x = 1\ny = 2", "func G() { }")]
    [InlineData("class C { } 5\nfunc G() { }", "class C { }", "!5", "func G() { }")]
    [InlineData("var X: Int\ngte() = 1", "var X: Int", "!gte() = 1")]
    [InlineData("var X: Int { get() = 1 }", "var X: Int", "!{ get() = 1 }")]
    [InlineData("var X: Int\nget( = 1", "!var X: Int\nget( = 1")]
    public void MistakeInADeclaration_GoesOnAtTheNext(string declarations, params string[] expected)
        => Assert.Equal(expected, TextsOf(ParseWithOneError(declarations, out var text).Declarations, text));

    [Fact]
    public void DirectiveBeforeAMistake_KeepsItsTokens()
    {
        var (unit, text, _) = Parse("let X: Int = 1\nimport System\nfoo\nfunc Main() { }");
        Assert.Equal(["let X: Int = 1", "!foo", "func Main() { }"], TextsOf(unit.Declarations, text));
    }

    [Fact]
    public void AbandonedCode_KeepsItsTokensAndItsMessage()
    {
        var (unit, _, _) = Parse("func Main() {\nG(1 2)\n}\nfun F() { }");

        var body = Assert.IsType<BlockFunctionBody>(Assert.IsType<FunctionDeclaration>(unit.Declarations[0]).Body).Block;
        var statement = Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(body.Statements)).Expression);
        Assert.Equal((5, "Expected ')', got '2'"), (statement.SkippedTokens.Length, statement.Message));
        var declaration = Assert.IsType<ErrorNode>(unit.Declarations[1]);
        Assert.Equal((6, "Expected declaration, got 'fun'"), (declaration.SkippedTokens.Length, declaration.Message));
    }

    /// <summary>
    /// What the code belongs to is not known then, so nothing but the first error is reported, and nothing is left of the file.
    /// </summary>
    [Theory]
    [InlineData("func F() {\nif a\nG()\n}\nH()\n}\nfunc G() { }", "3:1")]
    [InlineData("class C {\nfunc F()\nG()\n}\nfunc H() { }\n}", "3:1")]
    [InlineData("class C\nfunc F() { }\n}", "3:1")]
    [InlineData("func F() {\n}\n}\nfunc G() { }", "3:1")]
    [InlineData("class C {\nfunc F() {\nG()\ninit() { }\n}", "4:1")]
    [InlineData("func F() {\nif a {\nG()\n}\nfunc H() { }", "5:13")]
    [InlineData("func F(a Int) { }\nfunc G() {\nx = = 1", "1:10")]
    public void FileWhoseBracesDoNotMatch_IsOneError(string source, string position)
    {
        var unit = ParseWithOneError(source, out var text);

        var (line, column) = text.GetLineAndColumn(Assert.Single(Parse(source).Diagnostics).Span.Start);
        Assert.Equal(position, $"{line}:{column}");
        Assert.Equal(source, text.GetText(Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations)).Span));
    }

    /// <summary>
    /// The lexer has reported these, and what the parser misses after them follows from that.
    /// </summary>
    [Theory]
    [InlineData("func Main() {\nPrint(\"hello)\n}")]
    [InlineData("func Main() {\nG(\"a\", \"b)\nH()\n}")]
    [InlineData("func Main() {\nG('b)\nH()\n}")]
    [InlineData("func Main() {\nG(\"${ H(\")\nH()\n}")]
    [InlineData("func F(a: String = \"a) { }\nfunc Main() { }")]
    [InlineData("class C {\nlet X: String = F(\"a)\nfunc F() { }\n}")]
    [InlineData("func Main() {\nlet x = #\n}")]
    [InlineData("func Main() {\nlet s = \"a\n}")]
    [InlineData("class C {\n#\nfunc F() { }\n}")]
    [InlineData("class C {\nlet `my var: Int = 1\n}")]
    [InlineData("import System.`Te xt")]
    public void MistakeThatTheLexerReported_IsOneError(string source)
        => Assert.StartsWith("SILK0", Assert.Single(Parse(source).Diagnostics).Descriptor.Id, StringComparison.Ordinal);

    /// <summary>
    /// The lexer reports both quotes, and what is between them follows from that.
    /// </summary>
    [Theory]
    [InlineData("func Main() {\nlet c: Char = 'don't'\n}")]
    [InlineData("func F(): Char = 'it's'")]
    public void TextAfterAnErrorOfTheLexer_IsNoOtherError(string source)
        => Assert.All(Parse(source).Diagnostics, static error => Assert.StartsWith("SILK0", error.Descriptor.Id, StringComparison.Ordinal));

    [Fact]
    public void MistakeOnTheLineAfterAnErrorOfTheLexer_IsReported()
        => Assert.Equal(["SILK0009", "SILK1006"], Parse("func Main() {\nlet `a = 1\nG() H()\n}").Diagnostics.Select(static error => error.Descriptor.Id));

    [Theory]
    [InlineData("G(1 2)\n", "func Main() {\n", "}")]
    [InlineData("if a {\n", "func Main() {\n", "")]
    [InlineData("}\n", "func Main() {\n", "")]
    [InlineData("G(\n", "func Main() {\n", "}")]
    [InlineData("statik func F() { }\n", "class C {\n", "}")]
    [InlineData("class C {\n5\n", "", "")]
    [InlineData("fun F() { }\n", "", "")]
    [InlineData("var X: Int { }\n", "", "")]
    [InlineData("let object = class ", "", "")]
    public void ManyMistakes_TakeLinearTime(string mistake, string before, string after)
    {
        var source = before + string.Concat(Enumerable.Repeat(mistake, 50_000)) + after;
        var time = System.Diagnostics.Stopwatch.StartNew();

        Nesting.RunWithEnoughStack(() => new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source))).Parse());

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(60), $"It took {time.Elapsed}.");
    }
}
