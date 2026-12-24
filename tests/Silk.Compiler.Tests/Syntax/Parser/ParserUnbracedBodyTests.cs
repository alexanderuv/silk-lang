using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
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
    public void StrayTextAfterTheHeader_IsSkipped(string statements, string expected, params string[] missingBefore)
        => AssertParses(statements, expected, missingBefore);

    /// <summary>
    /// The statement is abandoned when the <c>{</c> may come later on the line, or no body follows.
    /// </summary>
    [Theory]
    [InlineData("if a then {\n    F()\n}\nG()", "<if a then {\n    F()\n}> | G()", "then")]
    [InlineData("if a and b { F() }\nelse { H() }\nG()", "<if a and b { F() }\nelse { H() }> | G()", "and")]
    [InlineData("while a do { F() }\nG()", "<while a do { F() }> | G()", "do")]
    [InlineData("while a F() H()\nG()", "<while a F() H()> | G()", "F")]
    [InlineData("while a F() else H()\nG()", "<while a F() else H()> | G()", "F")]
    [InlineData("if a F(1 +)\nG()", "<if a F(1 +)> | G()", "F")]
    [InlineData("if a F(), H()\nG()", "<if a F(), H()> | G()", "F")]
    [InlineData("if a;\nG()", "<if a> | G()", ";")]
    [InlineData("if a\nlet x = 1\nG()", "<if a> | let x = 1 | G()", "let")]
    [InlineData("if a F() }\nG()", "<if a F() }> | G()", "F")]
    public void StatementWithNoBody_IsAbandoned(string statements, string expected, params string[] missingBefore)
        => AssertParses(statements, expected, missingBefore);

    /// <summary>
    /// The next entry of a <c>when</c> is not the body of the statement in the entry before it.
    /// </summary>
    [Fact]
    public void StatementsInWhenEntries_EndBeforeTheNextEntry()
    {
        const string source = "when a {\n    1 -> if b\n        F()\n    2 -> for i in a F(i)\n    .C -> do F() while b\n    else -> G()\n}";

        var when = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(Parse(source, "F", "F", "F").Statements)).Expression);

        Assert.Equal(4, when.Entries.Length);
        Assert.IsType<IfExpression>(when.Entries[0].Body);
        Assert.IsType<ForStatement>(when.Entries[1].Body);
        Assert.IsType<DoWhileStatement>(when.Entries[2].Body);
    }

    /// <summary>
    /// The members and declarations after an initializer without braces stay whole, and so do the accessors.
    /// </summary>
    [Fact]
    public void InitializersWithoutBraces_LeaveTheNextMembersWhole()
    {
        const string members = "let A: Int = if a\n        1\n    else\n        2\n    let B: Int = if a 1 else 2\n"
            + "    var C: Int = if a 1 else 2\n        get() { return 1 }\n    func F(): Int = if a 1 else 2\n    let D: Int = 1";
        var source = $"class K {{\n    {members}\n}}\n{members.Replace("\n    ", "\n", StringComparison.Ordinal)}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(["1", "2", "1", "1", "1", "1", "2", "1", "1", "1"],
            parser.Diagnostics.Select(diagnostic => source.Substring(diagnostic.Span.Start, diagnostic.Span.Length)));
        Assert.All((IEnumerable<SyntaxNode>)[.. Assert.IsType<ClassDeclaration>(unit.Declarations[0]).Members, .. unit.Declarations.Skip(1)],
            static member => Assert.True(member is PropertyDeclaration or FunctionDeclaration));
        Assert.Equal(6, unit.Declarations.Length);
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
    /// The time stays linear, and the stack does not overflow, however many of them are in each other.
    /// </summary>
    [Theory]
    [InlineData("if a\n", "")]
    [InlineData("if a F(", ")")]
    [InlineData("if a F({ ", " })")]
    [InlineData("if a F({ ", " }) x y")]
    [InlineData("if a b\n    F()\n", "")]
    [InlineData("while a do ", "")]
    [InlineData("do F()\n", "while a\n")]
    public void ManyStatementsWithoutBraces_TakeLinearTime(string start, string end)
    {
        const int Count = 5_000;
        var source = $"func F() {{\n{string.Concat(Enumerable.Repeat(start, Count))}1{string.Concat(Enumerable.Repeat(end, Count))}\n}}";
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
        return string.Join(" | ", block.Statements.Select(DescribeStatement));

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
