using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Names in backticks stand wherever the grammar takes an <c>IDENTIFIER</c>, and a
/// malformed one leaves nothing for the parser to report.
/// </summary>
public sealed class ParserEscapedIdentifierTests
{
    private static CompilationUnit Parse(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    [Theory]
    [InlineData("x.`class`", "x.class", "class")]
    [InlineData("x?.`in`", "x?.in", "in")]
    [InlineData("x.`count`", "x.count", "count")]
    public void MemberName_IsTheSameWithOrWithoutBackticks(string escaped, string plain, string expected)
    {
        var escapedMember = Assert.IsType<MemberAccessExpression>(ParseExpression(escaped, out var escapedDiagnostics));
        var plainMember = Assert.IsType<MemberAccessExpression>(ParseExpression(plain, out var plainDiagnostics));

        Assert.Empty(escapedDiagnostics);
        Assert.Empty(plainDiagnostics);
        Assert.Equal(expected, escapedMember.Name);
        Assert.Equal(expected, plainMember.Name);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("self")]
    [InlineData("it")]
    [InlineData("when")]
    public void Expression_IsAName(string keyword)
    {
        var expression = ParseExpression($"`{keyword}`", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(keyword, Assert.IsType<IdentifierExpression>(expression).Name);
    }

    [Fact]
    public void NamedArgument_TakesItsNameWithoutBackticks()
    {
        var call = Assert.IsType<CallExpression>(ParseExpression("`is`(`object`: 1)", out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal("is", Assert.IsType<IdentifierExpression>(call.Callee).Name);
        Assert.Equal("object", Assert.Single(call.Arguments).Name?.Value);
    }

    [Fact]
    public void Declarations_ImportsAndTypes_TakeNamesInBackticks()
    {
        var unit = Parse("""
            namespace `in`.App
            import `out`.`ref`

            class `class`<`T`>(let `val`: `struct`) {
                let `get`: Int = 1
            }

            func `func`<`where`>(`vararg`: `where`): `class`<Int> { }
            """);

        Assert.Equal("in.App", unit.NamespaceDirective?.Name.FullName);
        Assert.Equal("out.ref", Assert.Single(unit.Imports).Name.FullName);
        var type = Assert.IsType<ClassDeclaration>(unit.Declarations[0]);
        Assert.Equal("class", type.Name.Value);
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
        Assert.Equal("func", function.Name.Value);
        var parameter = Assert.Single(function.Parameters);
        Assert.Null(parameter.VarargModifier);
        Assert.Equal("vararg", parameter.Name.Value);
        Assert.Equal("where", Assert.IsType<SimpleTypeSyntax>(parameter.Type).Name.Value);
        Assert.Equal("class", Assert.IsType<SimpleTypeSyntax>(function.ReturnType).Name.Value);
    }

    [Fact]
    public void Statements_StartingWithANameInBackticks_AreNotKeywordStatements()
    {
        var block = ParseBlock("""
            `return` = 1
            `while`(true)
            `for`@ for `in` in 1...3 { break@`for` }
            """, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Collection(
            block.Statements,
            s => Assert.Equal("return", Assert.IsType<IdentifierExpression>(Assert.IsType<AssignmentStatement>(s).Target).Name),
            s => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(s).Expression),
            s =>
            {
                var loop = Assert.IsType<ForStatement>(s);
                Assert.Equal("for", loop.Label?.Value);
                Assert.Equal("in", loop.Variable.Value);
            });
    }

    [Theory]
    [InlineData("let `class = 1", "SILK0009", "`class")]
    [InlineData("x = `class", "SILK0009", "`class")]
    [InlineData("let ` = 1", "SILK0009", "`")]
    [InlineData("let `1st = 1", "SILK0009", "`1st")]
    [InlineData("F(`class, `object`)", "SILK0009", "`class")]
    [InlineData("Print(\"${`class}\")", "SILK0009", "`class")]
    [InlineData("let `` = 1", "SILK0010", "``")]
    [InlineData("let `my var` = 1", "SILK0010", "`my var`")]
    [InlineData("F(`1st`: 1, `is`: 2)", "SILK0010", "`1st`")]
    [InlineData("let x: `System.Text` = y", "SILK0010", "`System.Text`")]
    public void MalformedName_IsTheOnlyError(string statement, string id, string name)
    {
        // The next statement is read as usual too.
        var block = ParseBlock($"{statement}\nlet `is` = 2", out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(id, diagnostic.Descriptor.Id);
        Assert.Equal(new TextSpan(BodyStart + statement.IndexOf('`'), name.Length), diagnostic.Span);
        Assert.Equal(2, block.Statements.Length);
        Assert.Equal("is", Assert.IsType<LocalDeclarationStatement>(block.Statements[1]).Name.Value);
    }

    [Fact]
    public void FoundEscapedName_IsQuotedAsWritten()
    {
        ParseExpression("F(1 `class`)", out var diagnostics);

        Assert.Equal("Expected ')', got '`class`'", Assert.Single(diagnostics).Message);
    }
}
