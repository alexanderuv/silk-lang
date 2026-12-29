using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Silk.Testing;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for the body of an <c>if</c>, a loop or a <c>try</c> without braces: each missing <c>{</c> is reported once,
/// and the statement is parsed with the body that it has.
/// </summary>
public sealed class ParserUnbracedBodyTests
{
    /// <summary>
    /// The line after the header is the body, with the ones after it that are indented deeper than the header.
    /// </summary>
    [Theory]
    [InlineData("for i in a\n    F(i)\nG()", "for { F(i) } | G()", "F")]
    [InlineData("for i in a\nF(i)\nG()", "for { F(i) } | G()", "F")]
    [InlineData("for i in a\n    F(i)\n    H(i)\nG()", "for { F(i) | H(i) } | G()", "F")]
    [InlineData("for i in a\n    F(i); H(i);\nG()", "for { F(i) | H(i) } | G()", "F")]
    [InlineData("for i in a\n    let x = i\n    F(x)\nG()", "for { let x = i | F(x) } | G()", "let")]
    [InlineData("for (i, j) in a\n    F(i)\nG()", "for { F(i) } | G()", "F")]
    [InlineData("while a\n    x = 1\nG()", "while { x = 1 } | G()", "x")]
    [InlineData("x@ while a\n    break@x\nG()", "while { break@x } | G()", "break")]
    [InlineData("if a &&\n        b\n    F()\nG()", "if { F() } | G()", "F")]
    [InlineData("if a\n    F()\nelse\n    H()\nG()", "if { F() } else { H() } | G()", "F", "H")]
    [InlineData("if a\nF()\nelse\nH()\nG()", "if { F() } else { H() } | G()", "F", "H")]
    [InlineData("if a\n    F();\nelse\n    H();\nG()", "if { F() } else { H() } | G()", "F", "H")]
    [InlineData("if a\n    F()\nelse { H() }\nG()", "if { F() } else { H() } | G()", "F")]
    [InlineData("if a { F() }\nelse\n    H()\nG()", "if { F() } else { H() } | G()", "H")]
    [InlineData("if a\n    F()\nelse if b\n    H()\nelse\n    I()\nG()", "if { F() } else if { H() } else { I() } | G()", "F", "H", "I")]
    [InlineData("do\n    F()\nwhile a\nG()", "do { F() } while a | G()", "F")]
    [InlineData("do\n    F()\n    while b { H() }\nwhile a\nG()", "do { F() | while { H() } } while a | G()", "F")]
    [InlineData("do\n    F()\n    while b\n        H()\nwhile a\nG()", "do { F() | while { H() } } while a | G()", "F", "H")]
    [InlineData("do\n    F()\n    while a\nG()", "do { F() } while a | G()", "F")]
    [InlineData("try\n    F()\ncatch e: E\n    H()\nfinally\n    I()\nG()", "try { F() } catch { H() } finally { I() } | G()", "F", "H", "I")]
    [InlineData("try\n    F()\ncatch\n    H()\nG()", "try { F() } catch { H() } | G()", "F", "H")]
    [InlineData("for i in a\n    if b\n        F(i)\n    else\n        H(i)\n    I(i)\nG()", "for { if { F(i) } else { H(i) } | I(i) } | G()", "if", "F", "H")]
    [InlineData("F(if a\n        1\n    else\n        2, 3)\nG()", "F(if a\n        1\n    else\n        2, 3) | G()", "1", "2")]
    [InlineData("F(if a x = 1\n2 else x = 2\n3)\nG()", "F(if a x = 1\n2 else x = 2\n3) | G()", "x", "x")]
    [InlineData("F(if a\nwhile b\nH()\n1\nelse 2)\nG()", "F(if a\nwhile b\nH()\n1\nelse 2) | G()", "while", "H", "2")]
    [InlineData("F(if a\nlet x = 1\nx\nelse 2)\nG()", "F(if a\nlet x = 1\nx\nelse 2) | G()", "let", "2")]
    [InlineData("do\nF()\nlet x = 1\nwhile x\nG()", "do { F() | let x = 1 } while x | G()", "F")]
    [InlineData("for i in a\n    if b F()\n    if c H()\nG()", "for { if { F() } | if { H() } } | G()", "if", "F", "H")]
    [InlineData("if a if b\n    F()\nelse\n    H()\nG()", "if { if { F() } else { H() } } | G()", "if b", "F", "H")]
    [InlineData("if a if b\n    F()\n    H()\nG()", "if { if { F() | H() } } | G()", "if b", "F")]
    [InlineData("if a\n    xs\n        .F()\nG()", "if { xs\n        .F() } | G()", "xs")]
    [InlineData("if a\n    F(if b\n        while c\n            H()\n        1\n    else 2)\nG()", "if { F(if b\n        while c\n            H()\n        1\n    else 2) } | G()", "F", "while", "H", "2")]
    public void BodyOnTheNextLine_IsParsed(string statements, string expected, params string[] missingBefore)
        => AssertParses(statements, expected, missingBefore);

    /// <summary>
    /// The rest of the header's line is the body. Another <c>{</c> that is missing on that line is not reported.
    /// </summary>
    [Theory]
    [InlineData("for i in a F(i)\nG()", "for { F(i) } | G()", "F")]
    [InlineData("while a x = 1; G()", "while { x = 1 } | G()", "x")]
    [InlineData("while a xs[0].F()\nG()", "while { xs[0].F() } | G()", "xs")]
    [InlineData("if a return\nG()", "if { return } | G()", "return")]
    [InlineData("if a F() else H()\nG()", "if { F() } else { H() } | G()", "F")]
    [InlineData("if a F()\nelse H()\nG()", "if { F() } else { H() } | G()", "F", "H")]
    [InlineData("if a F(); else H()\nG()", "if { F() } else { H() } | G()", "F", "H")]
    [InlineData("if a if b F() else H()\nG()", "if { if { F() } else { H() } } | G()", "if b")]
    [InlineData("do F() while a\nG()", "do { F() } while a | G()", "F")]
    [InlineData("do F()\nwhile a\nG()", "do { F() } while a | G()", "F")]
    [InlineData("do a.Each { F(it) }\nwhile b\nG()", "do { a.Each { F(it) } } while b | G()", "a.")]
    [InlineData("try F() catch e: E H() finally I()\nG()", "try { F() } catch { H() } finally { I() } | G()", "F")]
    [InlineData("try F() catch H()\nG()", "try { F() } catch { H() } | G()", "F")]
    [InlineData("if a F()\n    H()\nelse\n    I()\nG()", "if { F() | H() } else { I() } | G()", "F", "I")]
    [InlineData("F(if a 1 else 2, 3)\nG()", "F(if a 1 else 2, 3) | G()", "1")]
    [InlineData("F(if a x = 1; 2 else { 3 })\nG()", "F(if a x = 1; 2 else { 3 }) | G()", "x")]
    [InlineData("do F(); H() while a\nG()", "do { F() | H() } while a | G()", "F")]
    [InlineData("if a while b F() else H()\nG()", "if { while { F() } } else { H() } | G()", "while")]
    [InlineData("if a return\n    F()\nG()", "if { return | F() } | G()", "return")]
    [InlineData("F(if a return; 2 else { 3 })\nG()", "F(if a return; 2 else { 3 }) | G()", "return")]
    [InlineData("do break; F() while a\nG()", "do { break | F() } while a | G()", "break")]
    [InlineData("if a F({ if b H() })\nG()", "if { F({ if b H() }) } | G()", "F")]
    [InlineData("F({ if a 1 }, if b 2)\nG()", "F({ if a 1 }, if b 2) | G()", "1", "2")]
    [InlineData("if a F(); if b H()\nG()", "if { F() } | if { H() } | G()", "F", "H")]
    [InlineData("if a if b\n    if c F(1 +)\nG()", "if { if { <if c F(1 +)> } } | G()", "if b", "if c", "F")]
    [InlineData("if a if b if c\n    x = 1\n{ F() }\nG()", "if { if { if { x = 1 } } } | { F() } | G()", "if b", "x")]
    [InlineData("if a xs\n    .F()\nG()", "if { xs\n    .F() } | G()", "xs")]
    [InlineData("if a x - 1 else x -= 1\nG()", "if { x - 1 } else { x -= 1 } | G()", "x")]
    [InlineData("if a x -= 1\nG()", "if { x -= 1 } | G()", "x")]
    public void BodyOnTheLineOfTheHeader_IsParsed(string statements, string expected, params string[] missingBefore)
        => AssertParses(statements, expected, missingBefore);

    /// <summary>
    /// Text after the header that is no body, such as a <c>then</c>, does not keep the next lines from being it.
    /// What came before the text is unknown.
    /// </summary>
    [Theory]
    [InlineData("if a then\n    F()\nelse\n    H()\nG()", "if? { <then> | F() } else { H() } | G()", "then", "H")]
    [InlineData("if a:\n    F()\nG()", "if? { <:> | F() } | G()", ":")]
    [InlineData("while a do\n    F()\nG()", "while? { <do> | F() } | G()", "do")]
    [InlineData("for i in 0 to 3\n    F(i)\nG()", "for? { <to 3> | F(i) } | G()", "to")]
    [InlineData("if a = 1\n    F()\nG()", "if? { <= 1> | F() } | G()", "=")]
    [InlineData("if a and b\nelse\n    F()\nG()", "if? { <and b> } else { F() } | G()", "and", "F")]
    [InlineData("if a and (b)\n    F()\nG()", "if? { <and (b)> | F() } | G()", "and")]
    [InlineData("if a and -b\n    F()\nG()", "if? { <and -b> | F() } | G()", "and")]
    [InlineData("if a or .b\n    F()\nG()", "if? { <or .b> | F() } | G()", "or")]
    [InlineData("if a;\n    F()\nG()", "if? { <;> | F() } | G()", ";")]
    [InlineData("while a do\n    while b do\n        F()\nG()", "while? { <do> | while? { <do> | F() } } | G()", "do", "do")]
    public void StrayTextAfterTheHeader_IsSkipped(string statements, string expected, params string[] missingBefore)
        => AssertParses(statements, expected, missingBefore);

    /// <summary>
    /// The statement is abandoned when the <c>{</c> may come later on the line, or no body follows.
    /// </summary>
    [Theory]
    [InlineData("if a then {\n    F()\n}\nG()", "<if a then {\n    F()\n}> | G()", "then")]
    [InlineData("if a and b { F() }\nelse { H() }\nG()", "<if a and b { F() }\nelse { H() }> | G()", "and")]
    [InlineData("while a do { F() }\nG()", "<while a do { F() }> | G()", "do")]
    [InlineData("while a do { F() }\nwhile b { H() }\nG()", "<while a do { F() }> | while { H() } | G()", "do")]
    [InlineData("while a do F()\nwhile b do H()\nG()", "<while a do F()> | <while b do H()> | G()", "do", "do")]
    [InlineData("while a do F()\nwhile b { H() }\nG()", "<while a do F()> | while { H() } | G()", "do")]
    [InlineData("for i in a do F()\nwhile b\n    H()\nG()", "<for i in a do F()> | while { H() } | G()", "do", "H")]
    [InlineData("if a F() { H() }\nG()", "<if a F() { H() }> | G()", "F")]
    [InlineData("if a F() { }\n    H()\nG()", "<if a F() { }> | H() | G()", "F")]
    [InlineData("if a self.F() { H() }\nG()", "<if a self.F() { H() }> | G()", "self")]
    [InlineData("if a super.F() { H() }\nG()", "<if a super.F() { H() }> | G()", "super")]
    [InlineData("if a F({ if b\nH(1 +)\n}) x y\nG()", "<if a F({ if b\nH(1 +)\n}) x y> | G()", "F")]
    [InlineData("if a F({ if b if c\nH(1 +)\n}) x y\nG()", "<if a F({ if b if c\nH(1 +)\n}) x y> | G()", "F")]
    [InlineData("if a then (b)\nG()", "<if a then (b)> | G()", "then")]
    [InlineData("if a then [1]\nG()", "<if a then [1]> | G()", "then")]
    [InlineData("if a then -1\nG()", "<if a then -1> | G()", "then")]
    [InlineData("if a F(\n    1) H()\nG()", "<if a F(\n    1) H()> | G()", "F")]
    [InlineData("F(if a b c)\n    H()\nG()", "<F(if a b c)> | H() | G()", "b")]
    [InlineData("if a b\n    { F() }\nG()", "<if a b\n    { F() }> | G()", "b")]
    [InlineData("while a F() H()\nG()", "<while a F() H()> | G()", "F")]
    [InlineData("while a F() else H()\nG()", "<while a F() else H()> | G()", "F")]
    [InlineData("if a F(1 +)\nG()", "<if a F(1 +)> | G()", "F")]
    [InlineData("if a F(), H()\nG()", "<if a F(), H()> | G()", "F")]
    [InlineData("if a;\nG()", "<if a> | G()", ";")]
    [InlineData("if a\nlet x = 1\nG()", "<if a> | let x = 1 | G()", "let")]
    [InlineData("if a F() }\nG()", "<if a F() }> | G()", "F")]
    [InlineData("if a F() }\nif b }\n        H()\nG()", "<if a F() }> | <if b }> | H() | G()", "F", "}")]
    [InlineData("F(if a x = 1; 2 } else { 3 })\nG()", "<F(if a x = 1; 2 } else { 3 })> | G()", "x")]
    [InlineData("F(if a return; 2 } else { 3 })\nG()", "<F(if a return; 2 } else { 3 })> | G()", "return")]
    [InlineData("do break; F() } while a\nG()", "<do break; F() } while a> | G()", "break")]
    [InlineData("F(if a 1 else 2, { 3 })\n}\nG()", "<F(if a 1 else 2, { 3 })\n}> | G()", "1")]
    [InlineData("do F(); H() } while a\nG()", "<do F(); H() } while a> | G()", "F")]
    [InlineData("do\nF()\nH()\n} while a\nG()", "<do\nF()\nH()\n} while a> | G()", "F")]
    [InlineData("F(\"${if a 1 }\")\nG()", "<F(\"${if a 1 }\")> | G()", "1")]
    [InlineData("if a F({ if b H() } }) x y\nG()", "<if a F({ if b H() } }) x y> | G()", "F")]
    public void StatementWithNoBody_IsAbandoned(string statements, string expected, params string[] missingBefore)
        => AssertParses(statements, expected, missingBefore);

    /// <summary>
    /// The next entry of a <c>when</c> is not the body of the statement in the entry before it.
    /// </summary>
    [Fact]
    public void StatementsInWhenEntries_EndBeforeTheNextEntry()
    {
        const string source = "when a {\n    1 -> if b\n        F()\n    2 -> for i in a F(i)\n    .C -> do F() while b\n"
            + "    3 -> if b F(); H()\n    4 -> if b\n    x = 1\n    F()\n    5 -> if b F()\n"
            + "    6 -> if b\n    while c\n    x = 2\n    H()\n    7 -> if b return; F()\n    8 -> if b F(); else -> G()\n}";

        var when = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(Parse(source, "F", "F", "F", "F", "x", "F", "while", "x", "return", "F").Statements)).Expression);

        Assert.Equal(
            ["if { F() }", "for { F(i) }", "do { F() } while b", "if { F() | H() }", "if { x = 1 | F() }", "if { F() }",
                "if { while { x = 2 } | H() }", "if { return | F() }", "if { F() }", "G()"],
            when.Entries.Select(entry => Describe(entry.Body, source)));
    }

    /// <summary>
    /// The statement has no body when the next entry follows it.
    /// </summary>
    [Fact]
    public void StatementInAWhenEntryWithNoBody_IsAbandonedAtTheNextEntry()
    {
        const string source = "when a {\n    1 -> if b\n    2 -> F()\n}\nG()";

        var block = Parse(source, "2");

        Assert.Equal("<when a {\n    1 -> if b\n    2 -> F()\n}> | G()", Describe(block, source));
    }

    /// <summary>
    /// The members and declarations after an initializer without braces stay whole, and so do the accessors.
    /// </summary>
    [Fact]
    public void InitializersWithoutBraces_LeaveTheNextMembersWhole()
    {
        const string members = "let A: Int = if a\n        1\n    else\n        2\n    let B: Int = if a 1 else 2\n"
            + "    var C: Int = if a\n            1\n        else\n            2\n        get() { return 1 }\n    func F(): Int = if a 1 else 2\n"
            + "    var D: Int = if a 1 else 2\n        get() { return 1 }";
        var source = $"class K {{\n    {members}\n}}\n{members.Replace("\n    ", "\n", StringComparison.Ordinal)}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(["1", "2", "1", "1", "2", "1", "1", "1", "2", "1", "1", "2", "1", "1"],
            parser.Diagnostics.Select(diagnostic => source.Substring(diagnostic.Span.Start, diagnostic.Span.Length)));
        IEnumerable<SyntaxNode> declarations = [.. Assert.IsType<ClassDeclaration>(unit.Declarations[0]).Members, .. unit.Declarations.Skip(1)];
        Assert.All(declarations, static member => Assert.True(
            member is PropertyDeclaration { IsVar: false } or PropertyDeclaration { Accessors: not null } or FunctionDeclaration));
        Assert.Equal(6, unit.Declarations.Length);
    }

    /// <summary>
    /// The brackets of a member are found also after a <c>}</c> that belongs to the member before it.
    /// </summary>
    [Fact]
    public void InitializerInBrackets_AfterAnExtraCloseBrace_IsParsed()
    {
        const string source = "class K {\n    let A: Int = if a 1 }\n    let B: Int = F(if a 1 else 2)\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(parser.Parse().Declarations));

        Assert.Equal(2, parser.Diagnostics.Count);
        Assert.IsType<PropertyDeclaration>(type.Members[1]);
    }

    /// <summary>
    /// A member after a <c>;</c> is not in the body of the initializer before it.
    /// </summary>
    [Fact]
    public void MemberAfterAnInitializerOnItsLine_IsKept()
    {
        const string source = "class K {\n    let A: Int = if a 1; let B: Int = 2\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(parser.Parse().Declarations));

        Assert.Single(parser.Diagnostics);
        Assert.Equal(["A", "B"], type.Members.Select(member => source[Assert.IsType<PropertyDeclaration>(member).Name.Span.Start].ToString()));
    }

    /// <summary>
    /// The statement after a <c>;</c> in an initializer is in the outermost body without braces.
    /// </summary>
    [Fact]
    public void StatementAfterASemicolonInAnInitializer_IsInTheOutermostBody()
    {
        const string source = "class K {\n    let A: Int = if a if b 1; 2 else 3\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(parser.Parse().Declarations));

        var value = Assert.IsType<IfExpression>(Assert.IsType<PropertyDeclaration>(Assert.Single(type.Members)).Initializer);
        Assert.Equal(2, Assert.IsType<Block>(value.ThenBranch).Statements.Length);
        Assert.NotNull(value.ElseBranch);
    }

    /// <summary>
    /// An error in a body without braces abandons the member that it is in, unless braces around the statement contain it.
    /// </summary>
    [Theory]
    [InlineData("let A: Int = if a 1 + else 2", "1", true)]
    [InlineData("func A(): Int = if a F(1 +) else 2", "F", true)]
    [InlineData("let A: Int = F({ if a F(1 +) })", "F", false)]
    public void ErrorInABodyInAnInitializer_AbandonsTheMember(string member, string missingBefore, bool isAbandoned)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"class K {{\n{member}\nlet B: Int = 1\n}}")));

        var members = Assert.IsType<ClassDeclaration>(Assert.Single(parser.Parse().Declarations)).Members;

        Assert.Equal($"Expected '{{', got '{missingBefore}'", Assert.Single(parser.Diagnostics).Message);
        Assert.Equal(2, members.Length);
        Assert.Equal(isAbandoned, members[0] is ErrorNode);
        Assert.IsType<PropertyDeclaration>(members[1]);
    }

    /// <summary>
    /// The brackets of a statement are found also after a <c>}</c> that belongs to one before it.
    /// </summary>
    [Fact]
    public void BodyInBrackets_AfterAnExtraCloseBrace_IsParsed()
    {
        const string statements = "if a\n    F()\n}\nF(if a\n1\nelse\n2, 3)\nG()";
        const string entries = "when a {\n    1 -> { if b F() } }\n    2 -> F(if b 1 else 2, 3)\n    else -> G()\n}";

        Assert.Equal("<if a\n    F()\n}> | F(if a\n1\nelse\n2, 3) | G()", Describe(Parse(statements, "F", "1", "2"), statements));
        var when = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(Parse(entries, "F", "1").Statements)).Expression);
        Assert.Equal("F(if b 1 else 2, 3)", Describe(when.Entries[1].Body, entries));
    }

    /// <summary>
    /// Errors in the body and after it are reported too.
    /// </summary>
    [Fact]
    public void ErrorsInTheBody_AreReported()
    {
        const string source = "for i in a\n    F(i +)\n    H(i) I(i)\nG(]";

        var block = Parse(source, out var messages);

        Assert.Equal(
            [
                "Expected '{', got 'F'",
                "Unexpected ')'",
                "Consecutive statements on a line must be separated by ';' or a newline",
                "Unexpected ']'",
            ],
            messages);
        Assert.Equal("for { <F(i +)> | H(i) | <I(i)> } | <G(]>", Describe(block, source));
    }

    /// <summary>
    /// A declaration after a stray token is kept, in the body or after it.
    /// </summary>
    [Theory]
    [InlineData("if a\n    F()\n    ) let x = 1\n    H(x)\nG()", "if { F() } | <)> | let x = 1 | H(x) | G()", "Unexpected ')'")]
    [InlineData("if a\n    F()\n    / let x = 1\n    H(x)\nG()", "if { F() } | </> | let x = 1 | H(x) | G()", "Unexpected '/'")]
    [InlineData("if a\n    F()\n    - let x = 1\n    H(x)\nG()", "if { F() | <-> | let x = 1 | H(x) } | G()", "Unexpected 'let'")]
    [InlineData("if a\n    - let x = 1\n    H(x)\nG()", "if { <-> | let x = 1 | H(x) } | G()", "Unexpected 'let'")]
    [InlineData("if a )\nlet x = 1\nG()", "<if a )> | let x = 1 | G()")]
    [InlineData("if a )\n    let x = 1\n    H(x)\nG()", "if? { <)> | let x = 1 | H(x) } | G()")]
    [InlineData("if a ) let x = 1\nG()", "<if a ) let x = 1> | G()")]
    public void DeclarationAfterAStrayToken_IsKept(string source, string expected, params string[] errorsInTheBody)
    {
        var block = Parse(source, out var messages);

        Assert.Equal(errorsInTheBody, messages.Skip(1));
        Assert.Equal(expected, Describe(block, source));
    }

    /// <summary>
    /// The indented body of a <c>do</c> ends before a declaration that is not indented, so the declaration stays whole.
    /// </summary>
    [Fact]
    public void DeclarationAfterADoWithoutItsWhile_IsKept()
    {
        const string source = "do\n    F()\nlet x = 1 2\nG()";

        var block = Parse(source, out var messages);

        Assert.Equal(
            [
                "Expected '{', got 'F'",
                "Expected 'while' after 'do' block",
                "Consecutive statements on a line must be separated by ';' or a newline",
            ],
            messages);
        Assert.Equal("<do\n    F()> | <let x = 1 2> | G()", Describe(block, source));
    }

    /// <summary>
    /// A declaration after the last entry of a <c>when</c> whose <c>}</c> is missing gets no error of its own.
    /// </summary>
    [Fact]
    public void DeclarationAfterAnOpenWhen_IsNotReported()
    {
        Parse("when a {\n    1 -> if b\n        F()\nlet x = 1\nG()\n}\nH()", "F");
    }

    /// <summary>
    /// The errors on the lines of a body are kept when the statement fails after them, though it is on the line of
    /// another header.
    /// </summary>
    [Fact]
    public void ErrorsInTheBody_AreReportedWhenTheStatementFailsAfterIt()
    {
        Parse("if a if b\n    F(1 +)\n    H()\nelse x y\nG()", out var messages);

        Assert.Equal(["Expected '{', got 'if'", "Expected '{', got 'F'", "Unexpected ')'", "Expected '{', got 'x'"], messages);

        Parse("do do\n    F(1 +)\nwhile a b\nG()", out messages);

        Assert.Equal(["Expected '{', got 'do'", "Expected '{', got 'F'", "Unexpected ')'"], messages.Take(3));
    }

    /// <summary>
    /// The error at which the rest of the header's line failed as a body is not lost, when it is on a later line.
    /// </summary>
    [Fact]
    public void ErrorAfterAnAbandonedStatement_IsReported()
    {
        const string source = "if a b +\n) 1\nG()";

        var block = Parse(source, out var messages);

        Assert.Equal(["Expected '{', got 'b'", "Unexpected ')'"], messages);
        Assert.Equal("<if a b +> | <) 1> | G()", Describe(block, source));
    }

    /// <summary>
    /// An extra <c>}</c> is compared with the block that the abandoned statement is in, and not with the <c>when</c>
    /// that the error was in. The statement takes the <c>}</c> then, and goes on in its open <c>(</c>.
    /// </summary>
    [Fact]
    public void CloseBraceAfterAnErrorInAWhen_BelongsToTheStatement()
    {
        const string source = "    F(if a 1 else 2, when b { 1 -> x y }\n    }\n    G()";

        var block = Parse(source, out var messages);

        Assert.Equal(["Expected '{', got '1'", "Consecutive 'when' entries on a line must be separated by ';' or a newline"], messages);
        Assert.Equal("<F(if a 1 else 2, when b { 1 -> x y }\n    }\n    G()>", Describe(block, source));
    }

    /// <summary>
    /// Each <c>}</c> belongs to a statement whose <c>{</c> is missing, also when the braces of a lambda are in its body.
    /// </summary>
    [Fact]
    public void CloseBracesAfterSeveralStatements_BelongToThem()
    {
        const string source = "if a\nF() { 1 }\nif b\nH()\n}\n}\nG()";

        var block = Parse(source, "F", "H");

        Assert.Equal("<if a\nF() { 1 }\nif b\nH()\n}\n}> | G()", Describe(block, source));
    }

    /// <summary>
    /// A <c>}</c> that is as deep as the lines of a body belongs to a statement in it.
    /// </summary>
    [Fact]
    public void CloseBraceInTheBody_BelongsToAStatementInIt()
    {
        const string source = "for i in a\n    if b\n        F(i)\n    }\n    H(i)\nG()";

        var block = Parse(source, "if", "F");

        Assert.Equal("for { <if b\n        F(i)\n    }> | H(i) } | G()", Describe(block, source));
    }

    /// <summary>
    /// Only so many statements without braces are parsed in each other. One more is abandoned.
    /// </summary>
    [Theory]
    [InlineData(32, false)]
    [InlineData(33, true)]
    public void StatementsWithoutBraces_InEachOther_HaveALimit(int count, bool isAbandoned)
    {
        var source = $"{string.Concat(Enumerable.Repeat("if a\n", count))}F()\nG()";

        var statements = Describe(Parse(source, out _), source);

        Assert.Equal(isAbandoned, statements.Contains("<if a>", StringComparison.Ordinal));
        Assert.EndsWith(isAbandoned ? " } | F() | G()" : "{ F() }" + string.Concat(Enumerable.Repeat(" }", count - 1)) + " | G()", statements, StringComparison.Ordinal);
    }

    /// <summary>
    /// The time stays linear, and the stack does not overflow, however many of them are in each other.
    /// The row that skips lambdas is much slower while other tests run, so it has fewer.
    /// </summary>
    [Theory]
    [InlineData("if a\n", "")]
    [InlineData("if a F(", ")")]
    [InlineData("if a F({ ", " })")]
    [InlineData("if a F({ ", " }) x y", 1_000)]
    [InlineData("if a b\n    F()\n", "")]
    [InlineData("if a b\n{\n", "\n}")]
    [InlineData("while a do ", "")]
    [InlineData("do F()\n", "while a\n")]
    public void ManyStatementsWithoutBraces_TakeLinearTime(string start, string end, int count = 5_000)
    {
        var source = $"func F() {{\n{string.Concat(Enumerable.Repeat(start, count))}1{string.Concat(Enumerable.Repeat(end, count))}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source))).Parse();

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Fact]
    public void SpansOfNestedBodiesWithoutBraces_AreFoundInLinearTime()
    {
        // Asking each body for the spans of its first and last statements each time takes more than 2^30 steps.
        const int Count = 30;
        var source = string.Concat(Enumerable.Repeat("if a\n", Count)) + "F()";

        var block = Parse(source, out _);

        Assert.Equal(source.Length, Assert.Single(block.Statements).Span.Length);
    }

    /// <summary>
    /// A nested statement whose rest of the line fails is not parsed again for each one around it.
    /// </summary>
    [Theory]
    [InlineData("while a do", "")]
    [InlineData("if a try", "catch e 5")]
    [InlineData("if a if b", "else x y")]
    [InlineData("if a F(1 +", ") x y")]
    [InlineData("if a b +\nF({", "}) x y")]
    public void NestedStatementsWithoutBraces_AreParsedOnce(string header, string end)
    {
        // Parsing the body of each twice takes 2^20 steps, which is far over the limit but still ends.
        const int Count = 20;
        var lines = Enumerable.Range(0, Count).Select(depth => new string(' ', 4 * depth) + header)
            .Append(new string(' ', 4 * Count) + "F()")
            .Concat(Enumerable.Range(1, Count).Select(depth => new string(' ', 4 * (Count - depth)) + end));
        var time = System.Diagnostics.Stopwatch.StartNew();

        Parse(string.Join("\n", lines), out _);

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(5), $"It took {time.Elapsed}.");
    }

    private static void AssertParses(string statements, string expected, string[] missingBefore)
        => Assert.Equal(expected, Describe(Parse(statements, missingBefore), statements));

    /// <summary>
    /// Parses <paramref name="statements"/> in a function and asserts that the only errors are a missing <c>{</c>
    /// before each of <paramref name="missingBefore"/>, in order.
    /// </summary>
    private static Block Parse(string statements, params string[] missingBefore)
    {
        var block = Parse(statements, out var messages);

        Assert.Equal(missingBefore.Select(static text => $"Expected '{{', got '{text.Split(' ', '.')[0]}'"), messages);
        return block;
    }

    private static Block Parse(string statements, out IEnumerable<string> messages)
    {
        var text = SourceText.From($"func F() {{\n{statements}\n}}");
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        var unit = parser.Parse();

        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        messages = parser.Diagnostics.Select(static diagnostic => diagnostic.Message);
        return Assert.IsType<BlockFunctionBody>(Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations)).Body).Block;
    }

    /// <summary>
    /// Writes the statements of <paramref name="block"/> with a <c>|</c> between them. A body is in braces, an error
    /// statement in angle brackets, and a <c>?</c> marks a condition that is unknown.
    /// </summary>
    private static string Describe(Block block, string source)
    {
        return string.Join(" | ", block.Statements.Select(statement => Describe((SyntaxNode)statement, source)));
    }

    private static string Describe(SyntaxNode node, string source)
    {
        return node is Statement statement ? DescribeStatement(statement) : DescribeExpression((Expression)node);

        string TextOf(SyntaxNode node) => source.Substring(node.Span.Start - "func F() {\n".Length, node.Span.Length);

        string Body(SyntaxNode node) => node is Block body ? $"{{ {Describe(body, source)} }}" : DescribeExpression((Expression)node);

        string Mark(Expression condition) => condition is ErrorExpression ? "?" : "";

        string DescribeStatement(Statement statement) => statement switch
        {
            ForStatement loop => $"for{Mark(loop.Iterable)} {Body(loop.Body)}",
            WhileStatement loop => $"while{Mark(loop.Condition)} {Body(loop.Body)}",
            DoWhileStatement loop => $"do {Body(loop.Body)} while {TextOf(loop.Condition)}",
            ExpressionStatement { Expression: var expression } => DescribeExpression(expression),
            _ => TextOf(statement),
        };

        string DescribeExpression(Expression expression) => expression switch
        {
            IfExpression branches => $"if{Mark(branches.Condition)} {Body(branches.ThenBranch)}"
                + (branches.ElseBranch is { } other ? $" else {Body(other)}" : ""),
            TryExpression attempt => $"try {Body(attempt.Body)}"
                + string.Concat(attempt.CatchClauses.Select(clause => $" catch {Body(clause.Body)}"))
                + (attempt.FinallyClause is { } last ? $" finally {Body(last.Body)}" : ""),
            ErrorExpression => $"<{TextOf(expression)}>",
            _ => TextOf(expression),
        };
    }
}
