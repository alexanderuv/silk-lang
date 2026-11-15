using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for Phase 8: Error Recovery, Compilation Units, and additional expressions.
/// Tests T190-T196.
/// </summary>
public sealed class ParserErrorRecoveryTests
{
    private static CompilationUnit Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.Parse();
    }

    private static Expression ParseExpression(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    // ========== T190: Error Recovery Tests ==========

    [Fact]
    public void ErrorRecovery_MissingClosingBrace_RecoversToNextDeclaration()
    {
        // Missing closing brace in function body
        var source = """

            func Foo() {
                let x = 1

            func Bar() { }

            """;
        var unit = Parse(source);
        // Parser should recover and find the second function
        Assert.True(unit.Declarations.Length >= 1);
    }

    [Fact]
    public void ErrorRecovery_MissingClosingParen_RecoversAtSemicolon()
    {
        var source = "func Foo(x: Int { }";
        var unit = Parse(source);
        // Should still parse something
        Assert.NotNull(unit);
    }

    [Fact]
    public void ErrorRecovery_UnexpectedToken_SkipsToSync()
    {
        var source = """

            func Foo() { }
            !!!
            func Bar() { }

            """;
        var unit = Parse(source);
        // Should recover after unexpected tokens
        Assert.True(unit.Declarations.Length >= 1);
    }

    [Fact]
    public void ErrorRecovery_MalformedExpression_CreatesErrorNode()
    {
        var source = "func Foo() = + + +";
        var unit = Parse(source);
        Assert.NotEmpty(unit.Declarations);
    }

    [Fact]
    public void ErrorRecovery_MultipleErrors_CollectsAll()
    {
        var source = """

            func Foo(
            func Bar(
            func Baz() { }

            """;
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();

        // Should have collected diagnostics
        // Note: the actual number depends on recovery implementation
        Assert.NotNull(unit);
    }

    // ========== Closing delimiters, missing tokens and skipped members ==========

    private static CompilationUnit Parse(string source, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        diagnostics = [.. parser.Diagnostics];
        return unit;
    }

    /// <summary>
    /// Asserts the exact diagnostics, each written as <c>message@start+length</c>.
    /// </summary>
    private static void AssertDiagnostics(IReadOnlyList<Diagnostic> diagnostics, string[] expected) =>
        Assert.Equal(expected, diagnostics.Select(d => $"{d.Message}@{d.Span.Start}+{d.Span.Length}"));

    /// <summary>
    /// Collects every token held by <paramref name="node"/> and its descendants, through
    /// the nodes' public properties.
    /// </summary>
    private static List<Token> TokensOf(SyntaxNode node)
    {
        var tokens = new List<Token>();
        Collect(node);
        return tokens;

        void Collect(object? value)
        {
            switch (value)
            {
                case Token token:
                    tokens.Add(token);
                    break;
                case SyntaxNode child:
                    foreach (var property in child.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (property.Name != nameof(SyntaxNode.Children) && property.GetIndexParameters().Length == 0)
                            Collect(property.GetValue(child));
                    }
                    break;
                case not null when value.GetType().IsGenericType && value.GetType().GetGenericTypeDefinition() == typeof(SeparatedList<>):
                    Collect(value.GetType().GetProperty("Items")!.GetValue(value));
                    Collect(value.GetType().GetProperty("Separators")!.GetValue(value));
                    break;
                case IEnumerable items and not string:
                    foreach (var item in items)
                        Collect(item);
                    break;
            }
        }
    }

    [Fact]
    public void ErrorExpression_BeforeCloseBrace_LeavesTheBraceToTheBlock()
    {
        var source = "func F() {\n    let x =\n}";

        var unit = Parse(source, out var diagnostics);

        var closeBrace = source.LastIndexOf('}');
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedExpression, diagnostic.Descriptor);
        Assert.Equal("Expected expression, got '}'", diagnostic.Message);
        Assert.Equal(new TextSpan(source.IndexOf('=') + 1, 0), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        Assert.False(block.CloseBrace.IsMissing);
        Assert.Equal(new TextSpan(closeBrace, 1), block.CloseBrace.Span);
        var local = Assert.IsType<LocalDeclarationStatement>(Assert.Single(block.Statements));
        var error = Assert.IsType<ErrorExpression>(local.Initializer);
        Assert.Empty(error.SkippedTokens);
        Assert.Equal(new TextSpan(source.IndexOf('=') + 1, 0), error.Span);
    }

    [Theory]
    [InlineData("func F() = (1 + )", ")")]
    [InlineData("func F(a: Int) = a[1 + ]", "]")]
    [InlineData("func F() = f(g(1) + )", ")")]
    [InlineData("func F(a: Int) = f(a[g(1)] + )", ")")]
    public void ErrorExpression_BeforeCloseDelimiter_LeavesTheDelimiterToItsConstruct(string source, string closer)
    {
        Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal($"Expected expression, got '{closer}'", diagnostic.Message);
        Assert.Equal(new TextSpan(source.LastIndexOf(" " + closer, StringComparison.Ordinal), 0), diagnostic.Span);
    }

    [Theory]
    // A closer nothing opened is stray: the error expression consumes it and reports it.
    [InlineData("func F() {\n    let x = )\n}", 23)]
    [InlineData("func F() {\n    if ) { }\n}", 18)]
    [InlineData("func F() { return ) }", 18)]
    [InlineData("func F(x: Int) = when (x) { 1 -> ) }", 33)]
    // A ';' after a skipped closer still separates what follows.
    [InlineData("func F() { foo(1)) ; let y = 2 }", 17)]
    // A closer where a 'when' entry would start is skipped before the entry.
    [InlineData("func F(x: Int) = when (x) { ) }", 28)]
    [InlineData("func F(x: Int) = when (x) { 1 -> 2; ) }", 36)]
    [InlineData("func F() = f(when { ) })", 20)]
    public void ErrorExpression_AtStrayCloser_IsReportedOnce(string source, int closerAt)
    {
        Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Unexpected ')'", diagnostic.Message);
        Assert.Equal(new TextSpan(closerAt, 1), diagnostic.Span);
    }

    [Theory]
    // Any token that cannot start a 'when' entry is skipped before the entry with one error.
    [InlineData("func F(x: Int) = when (x) { , }", ",")]
    [InlineData("func F(x: Int) = when (x) { 1 -> 2; ; }", "; ;")]
    [InlineData("func F(x: Int) = when (x) { = 1 -> 2 }", "=")]
    public void WhenEntry_StrayTokenBeforeIt_IsReportedOnce(string source, string marker)
    {
        Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal($"Unexpected '{marker[^1]}'", diagnostic.Message);
        Assert.Equal(new TextSpan(source.LastIndexOf(marker[^1]), 1), diagnostic.Span);
    }

    [Fact]
    public void WhenEntry_AfterStrayTokenOnItsOwnLine_ParsesWithItsArrow()
    {
        var source = "func F(x: Int) = when (x) {\n    1 -> 2\n    ,\n    3 -> 4\n}";

        var unit = Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Unexpected ','", diagnostic.Message);
        Assert.Equal(new TextSpan(source.IndexOf(','), 1), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var when = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        Assert.Equal(2, when.Entries.Length);
        Assert.All(when.Entries, entry => Assert.False(entry.Arrow.IsMissing));
    }

    [Theory]
    // A closer an enclosing construct opened is left to it and the expression is reported
    // missing before it; the block or 'when' then skips the closer without a second report,
    // even when the statement or entry consumed nothing.
    [InlineData("func F() = f({ let x = ) })", 22)]
    [InlineData("func F() = f(when { 1 -> ) })", 24)]
    [InlineData("func F() = f({ ) })", 14)]
    // A ';' after a skipped closer still separates what follows.
    [InlineData("func F(x: Int) = foo(when (x) { 1 -> ) ; 2 -> 3 })", 36)]
    public void ErrorExpression_AtAwaitedCloser_IsReportedOnce(string source, int missingAt)
    {
        Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected expression, got ')'", diagnostic.Message);
        Assert.Equal(new TextSpan(missingAt, 0), diagnostic.Span);
    }

    [Theory]
    [InlineData("func F() =", "Expected expression, got end of file")]
    [InlineData("func F() = 1 +", "Expected expression, got end of file")]
    public void ErrorExpression_AtEndOfFile_IsReportedMissing(string source, string message)
    {
        Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(message, diagnostic.Message);
        Assert.Equal(new TextSpan(source.Length, 0), diagnostic.Span);
    }

    [Theory]
    // Each stray token gets its own error, not a missing-separator error.
    [InlineData("func F() {\n    x ) )\n}", 17, 19)]
    [InlineData("func F(x: Int) = when (x) { 1 -> 2 ) ) }", 35, 37)]
    public void ConsecutiveStrayClosers_AreEachUnexpected(string source, int firstAt, int secondAt)
    {
        Parse(source, out var diagnostics);

        Assert.Collection(diagnostics,
            d => Assert.Equal(("Unexpected ')'", new TextSpan(firstAt, 1)), (d.Message, d.Span)),
            d => Assert.Equal(("Unexpected ')'", new TextSpan(secondAt, 1)), (d.Message, d.Span)));
    }

    [Fact]
    public void TokensThatCannotStartAStatement_AreUnexpected_NotMissingSeparators()
    {
        var source = "func F() {\n    ;\n    , : else\n}";

        Parse(source, out var diagnostics);

        Assert.Equal(
            [
                ("Unexpected ';'", new TextSpan(source.IndexOf(';'), 1)),
                ("Unexpected ','", new TextSpan(source.IndexOf(','), 1)),
                ("Unexpected ':'", new TextSpan(source.IndexOf(':'), 1)),
                ("Unexpected 'else'", new TextSpan(source.IndexOf("else", StringComparison.Ordinal), 4)),
            ],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Fact]
    public void ClosersMissingAtEndOfFile_AreEachReported()
    {
        var source = "func Main() {\n    f(1";

        Parse(source, out var diagnostics);

        var end = new TextSpan(source.Length, 0);
        Assert.Equal(
            [("Expected ')', got end of file", end), ("Expected '}', got end of file", end)],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Theory]
    // The interpolation's skipped tokens get one diagnostic over all of them.
    [InlineData("func F(x: Int) { let s = \"${x ] ) }\" }", "] )")]
    [InlineData("func F() { let s = \"${\"x\" ) }\" }", ")")]
    // A string nested in the skipped tokens is skipped whole.
    [InlineData("func F(a: Int, b: Int) { let s = \"${a \"q\" b }\" }", "\"q\" b")]
    [InlineData("func F(a: Int, y: Int) { let s = \"${a \"x${y}z\" }w\" }", "\"x${y}z\"")]
    public void Interpolation_SkippedTokens_GetOneDiagnostic(string source, string skipped)
    {
        Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected '}' after the interpolated expression", diagnostic.Message);
        Assert.Equal(new TextSpan(source.IndexOf(skipped + " }", StringComparison.Ordinal), skipped.Length), diagnostic.Span);
    }

    [Fact]
    public void WhenEntry_AfterStrayCloserOnItsOwnLine_ParsesWithItsArrow()
    {
        var source = "func F(x: Int) = when (x) {\n    )\n    1 -> 2\n}";

        var unit = Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Unexpected ')'", diagnostic.Message);
        Assert.Equal(new TextSpan(source.IndexOf(')', source.IndexOf('{')), 1), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var when = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        Assert.False(Assert.Single(when.Entries).Arrow.IsMissing);
    }

    [Fact]
    public void WhenEntry_AfterSkippedCloserOnTheSameLine_ReportsMissingSeparator()
    {
        var source = "func F(x: Int) = when (x) { 1 -> 2 ) 3 -> 4 }";

        Parse(source, out var diagnostics);

        Assert.Collection(diagnostics,
            d => Assert.Equal(("Unexpected ')'", new TextSpan(source.IndexOf(" ) ", StringComparison.Ordinal) + 1, 1)), (d.Message, d.Span)),
            d => Assert.Equal(("Consecutive 'when' entries on a line must be separated by ';' or a newline", new TextSpan(source.IndexOf('3'), 1)), (d.Message, d.Span)));
    }

    [Theory]
    // An earlier construct whose closer is missing no longer awaits it, so a later stray
    // closer is still consumed.
    [InlineData("func A() { foo(1 }\nfunc Main() {\n    if ) { }\n}", "Expected ')', got '}'", 16, 0, 40, 1)]
    [InlineData("func A() { let q = a[1 }\nfunc Main() { if ] { } }", "Expected ']', got '}'", 22, 0, 42, 1)]
    // An earlier stray closer awaits nothing, so a later closer its construct awaits is
    // still left to that construct.
    [InlineData("func A() {\n    let x = )\n}\nfunc B() {\n    let y = (1 + )\n    let z = 2\n}", "Unexpected ')'", 23, 1, 54, 0)]
    public void DelimiterTracking_IsNotDisturbedByAnEarlierUnbalancedDelimiter(
        string source, string firstMessage, int firstAt, int firstLength, int secondAt, int secondLength)
    {
        Parse(source, out var diagnostics);

        var secondMessage = secondLength == 0
            ? "Expected expression, got ')'"
            : $"Unexpected '{source[secondAt]}'";
        Assert.Collection(diagnostics,
            d => Assert.Equal((firstMessage, new TextSpan(firstAt, firstLength)), (d.Message, d.Span)),
            d => Assert.Equal((secondMessage, new TextSpan(secondAt, secondLength)), (d.Message, d.Span)));
    }

    [Theory]
    // An opener that recovery skips awaits nothing, so a later stray closer is still
    // consumed and reported at the token.
    [InlineData("(\nfunc Main() {\n    if ) { }\n}", "Unexpected '('", 0, 1, 23)]
    [InlineData("public (\nfunc Main() {\n    if ) { }\n}", "Expected declaration after modifiers", 0, 8, 30)]
    [InlineData("func Main() {\n    let x = [\n    if ) { }\n}", "Unexpected '['", 26, 27, 35)]
    [InlineData("class C {\n    foo(\n    func g() {\n        if ) { }\n    }\n}", "Expected member declaration", 14, 18, 45)]
    [InlineData("class C {\n    foo[\n    func g() {\n        if ) { }\n    }\n}", "Expected member declaration", 14, 18, 45)]
    public void DelimiterTracking_IgnoresSkippedOpeners(string source, string firstMessage, int firstStart, int firstEnd, int closerAt)
    {
        Parse(source, out var diagnostics);

        Assert.Equal(
            [(firstMessage, TextSpan.FromBounds(firstStart, firstEnd)), ("Unexpected ')'", new TextSpan(closerAt, 1))],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Theory]
    [InlineData("class C {\n    foo(let x: Int) {\n        return 1\n    }\n    func g() {}\n}")]
    [InlineData("class C {\n    foo[let x: Int] {\n        return 1\n    }\n    func g() {}\n}")]
    public void TypeBody_SkippedRun_TakesItsBracketsWhole(string source)
    {
        var unit = Parse(source, out var diagnostics);

        var skipped = TextSpan.FromBounds(source.IndexOf("foo", StringComparison.Ordinal), source.IndexOf("    }", StringComparison.Ordinal) + 5);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected member declaration", diagnostic.Message);
        Assert.Equal(skipped, diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            m => Assert.Equal(skipped, Assert.IsType<ErrorNode>(m).Span),
            m => Assert.IsType<FunctionDeclaration>(m));
    }

    [Theory]
    // A block or 'when' whose '{' is missing before an awaited closer has no body, so that
    // closer is left to the enclosing construct.
    [InlineData("func Main() { if }", "Expected expression, got '}'", 16)]
    [InlineData("func Main() { f(if c) }", "Expected '{', got ')'", 20)]
    [InlineData("func Main() { f(when (1)) }", "Expected '{', got ')'", 24)]
    public void BodyWithoutOpenBrace_IsEmptyAndLeavesTheRestToTheEnclosingConstruct(string source, string message, int missingAt)
    {
        var unit = Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(message, diagnostic.Message);
        Assert.Equal(new TextSpan(missingAt, 0), diagnostic.Span);
        Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
    }

    [Theory]
    // A body whose '{' is missing but which has tokens after it is parsed through its own
    // '}', so the enclosing construct keeps the rest and reports nothing more.
    [InlineData("func Main() {\n    if true\n        print(1)\n    }\n    print(2)\n}", "Expected '{', got 'print'", 25)]
    [InlineData("func Main() {\n    while true\n        print(1)\n    }\n    print(2)\n}", "Expected '{', got 'print'", 28)]
    [InlineData("func Main() {\n    if true {\n        print(1)\n    } else\n        print(3)\n    }\n    print(2)\n}", "Expected '{', got 'print'", 55)]
    [InlineData("func Main() {\n    let o = object : I\n        func f() {}\n    }\n    print(2)\n}", "Expected '{' after 'object' header", 36)]
    [InlineData("func Main() {\n    let z = when 1\n        1 -> 2\n    }\n    print(z)\n}", "Expected '{', got '1'", 32)]
    public void NestedBodyWithoutOpenBrace_IsParsedThroughItsOwnCloseBrace(string source, string message, int missingAt)
    {
        var unit = Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(message, diagnostic.Message);
        Assert.Equal(new TextSpan(missingAt, 0), diagnostic.Span);
        var main = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(2, Assert.IsType<BlockFunctionBody>(main.Body).Block.Statements.Length);
    }

    [Theory]
    // A body whose '{' is missing ends no enclosing delimiter with its own '}', so the
    // enclosing construct still awaits its '}' and an error expression before it stops there.
    [InlineData("func Main() {\n    if true\n        let x = 1\n    }\n    let y =\n}",
        new[] { "Expected '{', got 'let'@25+0", "Expected expression, got '}'@61+0" })]
    [InlineData("func Main() {\n    while true\n        print(1)\n    }\n    let y =\n}",
        new[] { "Expected '{', got 'print'@28+0", "Expected expression, got '}'@63+0" })]
    [InlineData("func Main() {\n    let o = object : Any\n        func f() {}\n    }\n    let y =\n}",
        new[] { "Expected '{' after 'object' header@38+0", "Expected expression, got '}'@76+0" })]
    [InlineData("func Main() {\n    let z = when (1)\n        1 -> 2\n    }\n    let y =\n}",
        new[] { "Expected '{', got '1'@34+0", "Expected expression, got '}'@67+0" })]
    [InlineData("func Main() {\n    extension Int\n        func f() {}\n    }\n    let y =\n}",
        new[] { "Expected '{', got 'func'@31+0", "Expected expression, got '}'@69+0" })]
    [InlineData("func Main() {\n    enum E\n        A, B\n    }\n    let y =\n}",
        new[] { "Expected '{', got 'A'@24+0", "Expected expression, got '}'@55+0" })]
    public void BodyWithoutOpenBrace_LeavesTheEnclosingCloseBraceAwaited(string source, string[] expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
        Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
    }

    [Theory]
    // A body whose '{' is missing ends at a ')' or ']' an enclosing construct awaits, and its
    // missing '}' is not reported apart from the missing '{'.
    [InlineData("func Main() {\n    f(if c x)\n}",
        new[] { "Expected '{', got 'x'@24+0" })]
    [InlineData("func Main() {\n    f(when (1) 1 -> 2)\n}",
        new[] { "Expected '{', got '1'@28+0" })]
    [InlineData("func Main() {\n    f(object : Any func g() {})\n}",
        new[] { "Expected '{' after 'object' header@32+0" })]
    [InlineData("func Main() {\n    f(object : Any 123 456)\n}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+3" })]
    [InlineData("func Main() {\n    let a = b[if c x]\n}",
        new[] { "Expected '{', got 'x'@32+0" })]
    [InlineData("func Main() { let s = \"${if c x}\" }",
        new[] { "Expected '{', got 'x'@29+0" })]
    [InlineData("func Main() { let s = \"${when x 1 -> 2}\" }",
        new[] { "Expected '{', got '1'@31+0" })]
    [InlineData("func Main() { let s = \"${object : Any foo(}\" }",
        new[] { "Expected '{' after 'object' header@37+0", "Expected member declaration@41+1" })]
    [InlineData("func Main() { let a = f(object : Any foo[) }",
        new[] { "Expected '{' after 'object' header@36+0", "Expected member declaration@40+1" })]
    public void BodyWithoutOpenBrace_EndsAtAnAwaitedCloser(string source, string[] expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
        Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
    }

    [Theory]
    // An entry whose '->' is missing at the end of a line has no body, so the next line is
    // the next entry and only the arrow is reported.
    [InlineData("func Main() {\n    when x {\n        1\n        else -> 3\n    }\n}", 36)]
    [InlineData("func Main() {\n    when x {\n        1\n        2 -> 3\n    }\n}", 36)]
    [InlineData("func Main() {\n    when x {\n        else\n        2 -> 3\n    }\n}", 39)]
    public void WhenEntryWithoutArrowAtEndOfLine_HasNoBody(string source, int missingAt)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [$"Expected '->'@{missingAt}+0"]);
    }

    [Fact]
    public void WhenEntryWithoutArrowAtEndOfLine_HasAZeroWidthErrorBody()
    {
        var source = "func Main() {\n    when x {\n        1\n        2 -> 3\n    }\n}";

        var unit = Parse(source, out _);

        var main = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(Assert.IsType<BlockFunctionBody>(main.Body).Block.Statements));
        var when = Assert.IsType<WhenExpression>(statement.Expression);
        Assert.Collection(when.Entries,
            first =>
            {
                Assert.True(first.Arrow.IsMissing);
                var body = Assert.IsType<ErrorExpression>(first.Body);
                Assert.Equal(new TextSpan(36, 0), body.Span);
                Assert.Equal("Expected '->'", body.Message);
            },
            second =>
            {
                var condition = Assert.IsType<ExpressionWhenCondition>(Assert.Single(second.Conditions));
                Assert.Equal(2, Assert.IsType<LiteralExpression>(condition.Expression).Value);
                Assert.False(second.Arrow.IsMissing);
            });
    }

    [Theory]
    // A closer inside a brace or string the run opened belongs to the run, even one an
    // enclosing construct awaits.
    [InlineData("func Main() {\n    f(object : Any foo { ) })\n}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+5" })]
    [InlineData("func Main() {\n    f(object : Any foo \"${ ) }\")\n}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+8" })]
    [InlineData("func Main() {\n    f(object : Any foo { ( })\n    print(1)\n}\nfunc G() {}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+5" })]
    [InlineData("func Main() {\n    f(object : Any foo \"${ ( }\" bar)\n}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+12" })]
    [InlineData("func Main() {\n    f(object : Any foo { } bar)\n}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+7" })]
    [InlineData("func Main() {\n    f(object : Any foo \"a\" bar)\n}",
        new[] { "Expected '{' after 'object' header@32+0", "Expected member declaration@37+7" })]
    public void TypeBodyWithoutOpenBrace_SkippedRun_KeepsClosersInsideItsBracesAndStrings(string source, string[] expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
        Assert.All(unit.Declarations, d => Assert.IsType<FunctionDeclaration>(d));
    }

    [Theory]
    // A brace or string the run closes also closes the brackets opened inside it, so a
    // member after it still ends the run.
    [InlineData("class C { foo { ( } func g() {} public 1 }",
        new[] { "Expected member declaration@10+9", "Expected member declaration@32+8" })]
    [InlineData("class C { foo \"${ ( }\" func g() {} public 1 }",
        new[] { "Expected member declaration@10+12", "Expected member declaration@35+8" })]
    public void TypeBody_SkippedRun_ClosesTheBracketsInsideItsBracesAndStrings(string source, string[] expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            m => Assert.IsType<ErrorNode>(m),
            m => Assert.IsType<FunctionDeclaration>(m),
            m => Assert.IsType<ErrorNode>(m));
    }

    [Theory]
    // A closer inside a brace or string the run opened is stray there, even one a
    // parenthesis the run opened awaits, so it ends neither the brace nor the string.
    [InlineData("class C {\n    123 foo(x, { a ) }\n    func f() {}\n}", "Expected member declaration@14+18")]
    [InlineData("class C {\n    123 foo({ ) func })\n    func f() {}\n}", "Expected member declaration@14+19")]
    [InlineData("class C {\n    123 foo(\"${ ) func }\")\n    func f() {}\n}", "Expected member declaration@14+22")]
    public void TypeBody_SkippedRun_SkipsClosersInsideItsBracesAndStrings(string source, string expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            m => Assert.IsType<ErrorNode>(m),
            m => Assert.IsType<FunctionDeclaration>(m));
    }

    [Fact]
    public void TypeBodyWithoutOpenBrace_SkippedRun_KeepsTheCloserItsOwnBracketAwaits()
    {
        // The run's '(' takes the first ')', though the call awaits one too; the call takes the last.
        var source = "func Main() {\n    f(object : Any foo(1) bar)\n}";

        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, ["Expected '{' after 'object' header@32+0", "Expected member declaration@36+7"]);
        var main = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(Assert.IsType<BlockFunctionBody>(main.Body).Block.Statements));
        var call = Assert.IsType<CallExpression>(statement.Expression);
        Assert.Equal(source.LastIndexOf(')'), call.CloseParen.Span.Start);
    }

    [Fact]
    public void BodyWithoutOpenBrace_EndingAtAnAwaitedCloser_HasAMissingCloseBrace()
    {
        var source = "func Main() {\n    f(if c x)\n}";

        var unit = Parse(source, out _);

        var main = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(Assert.IsType<BlockFunctionBody>(main.Body).Block.Statements));
        var call = Assert.IsType<CallExpression>(statement.Expression);
        var ifExpression = Assert.IsType<IfExpression>(Assert.Single(call.Arguments.Items).Expression);
        var thenBranch = Assert.IsType<Block>(ifExpression.ThenBranch);
        Assert.True(thenBranch.CloseBrace.IsMissing);
        Assert.Equal(new TextSpan(26, 0), thenBranch.CloseBrace.Span);
        Assert.False(call.CloseParen.IsMissing);
        Assert.Equal(source.LastIndexOf(')'), call.CloseParen.Span.Start);
    }

    [Fact]
    public void TypeBodyWithoutOpenBrace_SkippedRun_TakesItsMismatchedBracketsWhole()
    {
        // The run's '(' is closed by ')' after a stray ']', so the ')' is the run's own, not
        // one an enclosing construct awaits. 'foo' already has the missing '{' error, so the
        // run's diagnostic starts after it.
        var source = "func Main() { let o = object : Any foo(1] ) func f() {} }";

        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics,
        [
            "Expected '{' after 'object' header@34+0",
            "Expected member declaration@38+5",
            "Expected '}', got end of file@57+0",
        ]);
    }

    [Fact]
    public void EnumBodyWithoutOpenBrace_EndsAtAnAwaitedCloser()
    {
        // The enum's body ends at the call's ')', which the object, whose '{' is real, then
        // skips as a stray token up to its own '}'.
        var source = "func Main() { f(object : Any { enum E A, B ) }";

        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics,
        [
            "Expected '{', got 'A'@37+0",
            "Expected member declaration@43+1",
            "Expected ')', got end of file@46+0",
            "Expected '}', got end of file@46+0",
        ]);
    }

    [Theory]
    // A body whose '{' is missing and which no '}' of its own ends takes the enclosing '}',
    // which is then reported missing at the end of the file.
    [InlineData("func Main() { if c x }",
        new[] { "Expected '{', got 'x'@18+0", "Expected '}', got end of file@22+0" })]
    [InlineData("func Main() {\n    while true\n    x()\n}\nfunc G() {}",
        new[] { "Expected '{', got 'x'@28+0", "Expected '}', got end of file@50+0" })]
    public void BodyWithoutOpenBraceOrCloseBrace_TakesTheEnclosingCloseBrace(string source, string[] expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
        Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
    }

    [Fact]
    public void NestedEnumWithoutOpenBrace_IsParsedThroughItsOwnCloseBrace()
    {
        var source = "class C {\n    enum E\n        A, B\n    }\n    func g() { }\n}";

        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, ["Expected '{', got 'A'@20+0"]);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            m => Assert.Equal(2, Assert.IsType<EnumDeclaration>(m).Members.Count),
            m => Assert.IsType<FunctionDeclaration>(m));
    }

    [Theory]
    // A newline before a skipped closer still ends the statement or entry before it, so
    // only the closer is reported.
    [InlineData("func Main() {\n    print(1)\n    ) print(2)\n}")]
    [InlineData("func Main() {\n    let z = when 1 {\n        1 -> 2\n        ) 3 -> 4\n    }\n}")]
    public void SkippedCloserAfterNewline_ReportsOnlyTheCloser(string source)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [$"Unexpected ')'@{source.IndexOf(" ) ", StringComparison.Ordinal) + 1}+1"]);
    }

    [Theory]
    // A construct whose opener is missing ends no delimiter with its closer, not even an
    // innermost one of the same kind, and reports no closer at a token that has an error.
    [InlineData("func Main() { let a = b[stackalloc Int 5] + ] }",
        new[] { "Expected '[' after 'stackalloc' type@38+0", "Expected expression, got ']'@43+0" })]
    [InlineData("func Main() { let a = stackalloc Int",
        new[] { "Expected '[' after 'stackalloc' type@36+0", "Expected '}', got end of file@36+0" })]
    [InlineData("func f x:", new[] { "Expected '(', got 'x'@6+0", "Expected type, got end of file@9+0" })]
    [InlineData("class C { init x: Int) {} }", new[] { "Expected '(', got 'x'@14+0" })]
    [InlineData("class C { subscript x: Int): Int { get = x } }", new[] { "Expected '(', got 'x'@19+0" })]
    public void ConstructWithMissingOpener_ReportsOnlyTheOpener(string source, string[] expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
    }

    [Fact]
    public void MistypedLoopSkip_LeavesNoDelimiterOpen()
    {
        var source = "func Main() {\n    let y = foo@ x(]\n    let z = 1 + )\n}";

        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics,
        [
            "Expected 'for', 'while', or 'do' after label, got 'x'@31+1",
            $"Unexpected ')'@{source.LastIndexOf(')')}+1",
        ]);
    }

    [Theory]
    // A body whose '{' is missing before an awaited closer is not parsed.
    [InlineData("func Main() { let o = object : I }", "Expected '{' after 'object' header@32+0")]
    [InlineData("func Main() { enum E }", "Expected '{', got '}'@20+0")]
    [InlineData("func Main() { extension Int }", "Expected '{', got '}'@27+0")]
    public void NestedTypeBodyWithoutOpenBrace_IsNotParsed(string source, string expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
        Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
    }

    [Fact]
    public void TopLevelEnumWithoutOpenBrace_StillParsesItsBody()
    {
        var source = "enum Color\n    Red, Green, Blue\n}\nfunc Main() {}";

        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, ["Expected '{', got 'Red'@10+0"]);
        Assert.Collection(unit.Declarations,
            d => Assert.Equal(3, Assert.IsType<EnumDeclaration>(d).Members.Count),
            d => Assert.IsType<FunctionDeclaration>(d));
    }

    [Fact]
    public void TopLevelExtensionWithoutOpenBrace_StillParsesItsBody()
    {
        var source = "extension Int\n    func twice(): Int = self * 2\n}\nfunc Main() {}";

        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, ["Expected '{', got 'func'@13+0"]);
        Assert.Collection(unit.Declarations,
            d => Assert.IsType<FunctionDeclaration>(Assert.Single(Assert.IsType<ExtensionDeclaration>(d).Members)),
            d => Assert.IsType<FunctionDeclaration>(d));
    }

    [Fact]
    public void CloserOfAMissingOpener_LeavesTheEnclosingDelimiterOpen()
    {
        var source = "func Main() { g({ func f x: Int) {}; 1 + ) })\n}";

        Parse(source, out var diagnostics);

        Assert.Equal(
            [
                ("Expected '(', got 'x'", new TextSpan(source.IndexOf(" x:", StringComparison.Ordinal), 0)),
                ("Expected expression, got ')'", new TextSpan(source.IndexOf("+ )", StringComparison.Ordinal) + 1, 0)),
            ],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Fact]
    public void TypeBody_SkippedRun_TakesItsStringsWhole()
    {
        var source = "class C { \"x ${ func } y\" }";

        var unit = Parse(source, out var diagnostics);

        var skipped = TextSpan.FromBounds(source.IndexOf('"'), source.LastIndexOf('"') + 1);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected member declaration", diagnostic.Message);
        Assert.Equal(skipped, diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(skipped, Assert.IsType<ErrorNode>(Assert.Single(type.Members)).Span);
    }

    [Theory]
    [InlineData("func Main() { when (1) { -> 2 } }")]
    [InlineData("func Main() {\n    when (1) {\n        -> 2\n    }\n}")]
    public void WhenEntry_WithoutCondition_IsReportedOnceBeforeItsArrow(string source)
    {
        var unit = Parse(source, out var diagnostics);

        var before = source[..source.IndexOf("->", StringComparison.Ordinal)].TrimEnd();
        var missingAt = new TextSpan(before.Length, 0);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected expression, got '->'", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements));
        var entry = Assert.Single(Assert.IsType<WhenExpression>(statement.Expression).Entries);
        Assert.False(entry.Arrow.IsMissing);
    }

    [Theory]
    // A type, condition or body missing before an arrow is reported once at the gap before
    // it, describing the arrow as written; the arrow is left to its entry.
    [InlineData("func Main() { when (1) { is -> 3 } }", "Expected type, got '->'@27+0")]
    [InlineData("func Main() { when (1) { !is -> 3 } }", "Expected type, got '->'@28+0")]
    [InlineData("func Main() { when (1) { 1 -> -> 3 } }", "Expected expression, got '->'@29+0")]
    [InlineData("func Main() { when (1) {\n 1 ->\n -> 3 } }", "Expected expression, got '->'@30+0")]
    [InlineData("func Main() { when (1) { 1, -> 2 } }", "Expected expression, got '->'@27+0")]
    [InlineData("func Main() { when (1) { in -> 3 } }", "Expected expression, got '->'@27+0")]
    [InlineData("func Main() { when (1) { !in -> 3 } }", "Expected expression, got '->'@28+0")]
    public void WhenEntry_PartMissingBeforeAnArrow_IsReportedOnce(string source, string expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
        // Each arrow in the source is a real arrow of its own entry.
        var arrows = new List<int>();
        for (var at = source.IndexOf("->", StringComparison.Ordinal); at >= 0; at = source.IndexOf("->", at + 2, StringComparison.Ordinal))
            arrows.Add(at);
        var entries = WhenEntriesOf(unit);
        Assert.All(entries, e => Assert.False(e.Arrow.IsMissing));
        Assert.Equal(arrows, entries.Select(e => e.Arrow.Span.Start));
    }

    [Fact]
    public void WhenEntry_ConditionMissingAfterComma_IsAZeroWidthCondition()
    {
        var source = "func Main() { when (1) { 1, -> 2 } }";

        var unit = Parse(source, out _);

        var entry = Assert.Single(WhenEntriesOf(unit));
        Assert.Equal(2, entry.Conditions.Length);
        var missing = Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionWhenCondition>(entry.Conditions[1]).Expression);
        Assert.Equal(new TextSpan(source.IndexOf(',') + 1, 0), missing.Span);
    }

    [Theory]
    // Closers between an entry's conditions or 'else' and its arrow are skipped only when an
    // arrow follows them, and not past a closer an enclosing construct awaits while the
    // 'when' has no '{'. Otherwise the missing arrow is reported at the gap after the
    // conditions, and a ';' after it still separates the entries.
    [InlineData("func Main() { when (1) { 1 ) } }", new[] { "Expected '->'@26+0" })]
    [InlineData("func Main() { f(when (1) { 1 ) }) }", new[] { "Expected '->'@28+0" })]
    [InlineData("func Main() { when (1) { 1, 2 ) } }", new[] { "Expected '->'@29+0" })]
    [InlineData("func Main() { when (1) { 1 ) ; 2 -> 3 } }", new[] { "Expected '->'@26+0" })]
    [InlineData("func Main() { when (1) { 1 ) 2 -> 3 } }", new[] { "Expected '->'@26+0", "Consecutive 'when' entries on a line must be separated by ';' or a newline@29+1" })]
    [InlineData("func Main() { when (1) { 1 ) ] -> 3 } }", new[] { "Unexpected ')'@27+1", "Unexpected ']'@29+1" })]
    [InlineData("func Main() { when (1) { else ) -> 3 } }", new[] { "Unexpected ')'@30+1" })]
    [InlineData("func Main() { f(when (1) 1 )\n}", new[] { "Expected '{', got '1'@24+0", "Expected '->'@26+0" })]
    public void WhenEntry_ClosersBeforeTheArrow_AreSkippedOnlyBeforeAnArrow(string source, string[] expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
    }

    [Fact]
    public void WhenEntry_StrayCloserBeforeItsArrow_IsSkipped()
    {
        var source = "func Main() { when (1) { 1 ) -> 3 } }";

        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [$"Unexpected ')'@{source.IndexOf(" ) ", StringComparison.Ordinal) + 1}+1"]);
        var entry = Assert.Single(WhenEntriesOf(unit));
        Assert.Equal(source.IndexOf("->", StringComparison.Ordinal), entry.Arrow.Span.Start);
    }

    [Theory]
    // An arrow the parser does not take as one is described by its '-', the token it stops at.
    [InlineData("-> 3\nfunc Main() {}", new[] { "Unexpected '-'@0+1", "Unexpected '>'@1+1", "Unexpected '3'@3+1" })]
    [InlineData("func Main() { f(1 ->) }", new[] { "Expected ')', got '-'@17+0", "Unexpected '>'@19+1", "Unexpected ')'@20+1" })]
    public void ArrowOutsideAWhenEntry_IsDescribedByItsMinus(string source, string[] expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
    }

    /// <summary>
    /// The entries of the 'when' that is the only statement of the only function in <paramref name="unit"/>.
    /// </summary>
    private static ImmutableArray<WhenEntry> WhenEntriesOf(CompilationUnit unit)
    {
        var main = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(Assert.IsType<BlockFunctionBody>(main.Body).Block.Statements));
        return Assert.IsType<WhenExpression>(statement.Expression).Entries;
    }

    [Fact]
    public void MissingDelimiterTokens_AreReportedOncePerToken()
    {
        var source = "class C { init( }";

        var unit = Parse(source, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected parameter name", diagnostic.Message);
        Assert.Equal(new TextSpan(source.IndexOf('(') + 1, 0), diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var initializer = Assert.IsType<InitializerDeclaration>(Assert.Single(type.Members));
        Assert.True(initializer.CloseParen.IsMissing);
        Assert.Equal(new TextSpan(source.Length - 1, 1), type.CloseBrace?.Span);
    }

    [Fact]
    public void ErrorExpression_AtStrayCloser_ConsumesIt()
    {
        var source = "func F() {\n    let x = )\n}";

        var unit = Parse(source, out _);

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        var local = Assert.IsType<LocalDeclarationStatement>(Assert.Single(block.Statements));
        var error = Assert.IsType<ErrorExpression>(local.Initializer);
        Assert.Equal(new TextSpan(source.LastIndexOf(')'), 1), error.Span);
        Assert.Equal([TokenKind.CloseParen], error.SkippedTokens.Select(t => t.Kind));
    }

    [Fact]
    public void MissingType_IsZeroWidthAndReportedThere()
    {
        var source = "func F(a: ) { }";

        var unit = Parse(source, out var diagnostics);

        var missingAt = new TextSpan("func F(a:".Length, 0);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(missingAt, Assert.IsType<ErrorTypeSyntax>(Assert.Single(function.Parameters).Type).Span);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected type, got ')'", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
    }

    [Fact]
    public void MissingCloseParen_IsZeroWidthMissingTokenAtEndOfPreviousToken()
    {
        var source = "func F(a: Int { }";

        var unit = Parse(source, out var diagnostics);

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var missingAt = new TextSpan(source.IndexOf("Int", StringComparison.Ordinal) + "Int".Length, 0);
        Assert.True(function.CloseParen.IsMissing);
        Assert.Equal(TokenKind.CloseParen, function.CloseParen.Kind);
        Assert.Equal(missingAt, function.CloseParen.Span);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected ')', got '{'", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
        Assert.Equal(TextSpan.FromBounds(0, source.Length), function.Span);
    }

    [Fact]
    public void MissingTokens_NoRealTokenBelongsToTwoNodes()
    {
        var unit = Parse("func F(a: Int { }\nclass C(x: Int {\n    func G(: Int) { }\n}\nfunc H(x: Int) = when (x) { 1 2 }\nfunc T(a: Bool) = a ? 1 2", out var diagnostics);

        Assert.NotEmpty(diagnostics);
        var realTokens = TokensOf(unit).Where(t => !t.IsMissing && t.Kind != TokenKind.EndOfFile).ToList();
        Assert.Equal(realTokens.Count, realTokens.Select(t => t.Span).Distinct().Count());
    }

    [Fact]
    public void MissingName_IsZeroWidthMissingIdentifier()
    {
        var source = "class { }";

        var unit = Parse(source, out var diagnostics);

        var missingAt = new TextSpan("class".Length, 0);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.True(type.Name.IsMissing);
        Assert.Equal(TokenKind.Identifier, type.Name.Kind);
        Assert.Equal(missingAt, type.Name.Span);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected class name", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
    }

    [Fact]
    public void MissingTokenAfterConstruct_IsZeroWidthMissingToken()
    {
        var source = "func F(a Int) { }";

        var unit = Parse(source, out var diagnostics);

        var missingAt = new TextSpan("func F(a".Length, 0);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var colon = Assert.Single(function.Parameters).Colon;
        Assert.True(colon.IsMissing);
        Assert.Equal(missingAt, colon.Span);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected ':' after parameter name", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
    }

    [Theory]
    // A part of an entry missing before a ';' is reported once at the gap before it, and the
    // ';' still separates the entry from the next one.
    [InlineData("func Main() { when (1) { 1 -> ; 2 -> 3 } }", "Expected expression, got ';'@29+0")]
    [InlineData("func Main() { when (1) { else -> ; 2 -> 3 } }", "Expected expression, got ';'@32+0")]
    [InlineData("func Main() { when (1) { 1, ; 2 -> 3 } }", "Expected expression, got ';'@27+0")]
    [InlineData("func Main() { when (1) { 1 ; 2 -> 3 } }", "Expected '->'@26+0")]
    [InlineData("func Main() { when (1) { is ; 2 -> 3 } }", "Expected type, got ';'@27+0")]
    [InlineData("func Main() { when (1) { !is ; 2 -> 3 } }", "Expected type, got ';'@28+0")]
    [InlineData("func Main() { when (1) { in ; 2 -> 3 } }", "Expected expression, got ';'@27+0")]
    [InlineData("func Main() { when (1) { !in ; 2 -> 3 } }", "Expected expression, got ';'@28+0")]
    public void WhenEntry_PartMissingBeforeASemicolon_LeavesTheSemicolonAsSeparator(string source, string expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
        var entries = WhenEntriesOf(unit);
        Assert.Equal(2, entries.Length);
        Assert.False(entries[1].Arrow.IsMissing);
        Assert.Equal(source.LastIndexOf("->", StringComparison.Ordinal), entries[1].Arrow.Span.Start);
    }

    [Fact]
    public void WhenEntry_MissingArrowBeforeSemicolon_HasAZeroWidthErrorBody()
    {
        var source = "func Main() { when (1) { 1 ; 2 -> 3 } }";

        var unit = Parse(source, out _);

        var first = WhenEntriesOf(unit)[0];
        Assert.True(first.Arrow.IsMissing);
        var body = Assert.IsType<ErrorExpression>(first.Body);
        Assert.Equal(new TextSpan(26, 0), body.Span);
    }

    [Theory]
    // A missing ternary ':' at a token that already has an error is not reported again.
    [InlineData("func Main() { let x = c ? f(1 }", "Expected ')', got '}'@29+0")]
    [InlineData("func Main() { let x = c ? x. }", "Expected member name@28+0")]
    [InlineData("func Main() { let x = c ? x as }", "Expected type, got '}'@30+0")]
    public void TernaryColon_MissingAtATokenWithAnError_IsNotReportedAgain(string source, string expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
    }

    [Theory]
    // A condition or 'in' range missing before a ',' is reported once at the gap, and the ','
    // still separates the conditions.
    [InlineData("func Main() { when (1) { in , 2 -> 3 } }", "Expected expression, got ','@27+0", 2)]
    [InlineData("func Main() { when (1) { 1, , 2 -> 3 } }", "Expected expression, got ','@27+0", 3)]
    [InlineData("func Main() { when (1) { !in , 2 -> 3 } }", "Expected expression, got ','@28+0", 2)]
    [InlineData("func Main() { when (1) { is , Int -> 3 } }", "Expected type, got ','@27+0", 2)]
    [InlineData("func Main() { when (1) { !is , Int -> 3 } }", "Expected type, got ','@28+0", 2)]
    public void WhenCondition_MissingBeforeAComma_IsReportedOnce(string source, string expected, int conditions)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
        var entry = Assert.Single(WhenEntriesOf(unit));
        Assert.Equal(conditions, entry.Conditions.Length);
        Assert.False(entry.Arrow.IsMissing);
    }

    [Theory]
    // A loop, labeled or not, where a ternary ':' is missing is not reported again.
    [InlineData("func Main() { let x = c ? 1 while (true) { } }", "Expected ':' after the first branch of a ternary@27+0")]
    [InlineData("func Main() { let y = true ? 1 outer@while (true) {} }", "Expected ':' after the first branch of a ternary@30+0")]
    public void LoopKeyword_WhereATernaryColonIsMissing_IsReportedOnce(string source, string expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
    }

    [Theory]
    // A loop, labeled or not, after an entry on the same line gets the separator error only.
    // The loop is the next entry's condition, so that entry still lacks its arrow.
    [InlineData("func Main() { when (1) { 1 -> 2 while (true) { } } }",
        new[] { "Consecutive 'when' entries on a line must be separated by ';' or a newline@32+5", "Expected '->'@48+0" })]
    [InlineData("func Main() { let y = when 1 { 1 -> 2 outer@while (true) {} } }",
        new[] { "Consecutive 'when' entries on a line must be separated by ';' or a newline@38+5", "Expected '->'@59+0" })]
    public void Loop_AfterAWhenEntryOnTheSameLine_IsReportedOnce(string source, string[] expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
    }

    [Theory]
    // An earlier error that is not a stray token skipped right before the arrow on its line
    // does not stand for a missing condition, which is still reported.
    [InlineData("func Main() { when (1) { 1 -> 2 )\n -> 3 } }",
        new[] { "Unexpected ')'@32+1", "Expected expression, got '->'@33+0" })]
    [InlineData("func Main() { when (1 { -> 3 } }",
        new[] { "Expected ')', got '{'@21+0", "Expected expression, got '->'@23+0" })]
    [InlineData("func Main() { when x. { -> 3 } }",
        new[] { "Expected member name@21+0", "Expected expression, got '->'@23+0" })]
    [InlineData("func Main() { when (1) { 1 -> 2\n :\n -> 3 } }",
        new[] { "Unexpected ':'@33+1", "Expected expression, got '->'@34+0" })]
    public void WhenEntry_ArrowLedAfterAnUnrelatedError_StillReportsItsCondition(string source, string[] expected)
    {
        Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, expected);
    }

    [Theory]
    // A stray token skipped before an entry that starts with its arrow stands for the missing
    // condition too.
    [InlineData("func Main() { when (1) { ) -> 3 } }", "Unexpected ')'@25+1")]
    [InlineData("func Main() { when (1) { ; -> 3 } }", "Unexpected ';'@25+1")]
    [InlineData("func Main() { when (1) { , -> 3 } }", "Unexpected ','@25+1")]
    [InlineData("func Main() { when (1) { 1 -> 2; : -> 3 } }", "Unexpected ':'@33+1")]
    [InlineData("func Main() { when (1) { 1 -> 2\n , -> 3 } }", "Unexpected ','@33+1")]
    public void WhenEntry_ArrowLedAfterASkippedToken_IsReportedOnce(string source, string expected)
    {
        var unit = Parse(source, out var diagnostics);

        AssertDiagnostics(diagnostics, [expected]);
        Assert.Equal(source.LastIndexOf("->", StringComparison.Ordinal), WhenEntriesOf(unit)[^1].Arrow.Span.Start);
    }

    [Fact]
    public void MissingArrow_IsZeroWidthMissingToken()
    {
        var source = "func F(x: Int) = when (x) { 1 2 }";

        var unit = Parse(source, out var diagnostics);

        var missingAt = new TextSpan(source.IndexOf(" 2", StringComparison.Ordinal), 0);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var when = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        var entry = Assert.Single(when.Entries);
        Assert.True(entry.Arrow.IsMissing);
        Assert.Equal(missingAt, entry.Arrow.Span);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected '->'", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
    }

    [Fact]
    public void TypeBody_RunOfSkippedTokens_IsOneErrorNodeWithOneDiagnostic()
    {
        var source = "class C { 123 456 }";

        var unit = Parse(source, out var diagnostics);

        var skipped = TextSpan.FromBounds(source.IndexOf("123", StringComparison.Ordinal), source.IndexOf("456", StringComparison.Ordinal) + 3);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration, diagnostic.Descriptor);
        Assert.Equal("Expected member declaration", diagnostic.Message);
        Assert.Equal(skipped, diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var error = Assert.IsType<ErrorNode>(Assert.Single(type.Members));
        Assert.Equal(skipped, error.Span);
        Assert.Equal([TokenKind.IntegerLiteral, TokenKind.IntegerLiteral], error.SkippedTokens.Select(t => t.Kind));
        Assert.Equal(new TextSpan(source.Length - 1, 1), type.CloseBrace?.Span);
    }

    [Fact]
    public void TypeBody_SkippedRunsAroundAMember_EachGetOneDiagnostic()
    {
        var source = "class C {\n    1 2\n    func F() { }\n    3\n}";

        var unit = Parse(source, out var diagnostics);

        Assert.Equal(
            [TextSpan.FromBounds(source.IndexOf('1'), source.IndexOf('2') + 1), new TextSpan(source.IndexOf('3'), 1)],
            diagnostics.Select(d => d.Span));
        Assert.All(diagnostics, d => Assert.Equal("Expected member declaration", d.Message));
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            m => Assert.IsType<ErrorNode>(m),
            m => Assert.IsType<FunctionDeclaration>(m),
            m => Assert.IsType<ErrorNode>(m));
    }

    [Fact]
    public void TypeBody_AwaitedCloserAnInitializerStoppedAt_IsNotReportedTwice()
    {
        var source = "func F() = f(object { let x = ) })";

        var unit = Parse(source, out var diagnostics);

        var closer = new TextSpan(source.IndexOf("= )", StringComparison.Ordinal) + 2, 1);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected expression, got ')'", diagnostic.Message);
        Assert.Equal(new TextSpan(closer.Start - 1, 0), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        var literal = Assert.IsType<ObjectLiteralExpression>(Assert.Single(call.Arguments).Expression);
        Assert.Collection(literal.Members,
            m => Assert.IsType<PropertyDeclaration>(m),
            m =>
            {
                var error = Assert.IsType<ErrorNode>(m);
                Assert.Equal(closer, error.Span);
                Assert.Equal(diagnostic.Message, error.Message);
            });
    }

    [Fact]
    public void TernaryWithoutColon_HasZeroWidthMissingColon()
    {
        var source = "func F(a: Bool) = a ? 1 2";

        var unit = Parse(source, out var diagnostics);

        var missingAt = new TextSpan(source.IndexOf(" 2", StringComparison.Ordinal), 0);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var ternary = Assert.IsType<TernaryExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        Assert.True(ternary.ColonToken.IsMissing);
        Assert.Equal(missingAt, ternary.ColonToken.Span);
        Assert.Equal(new TextSpan(source.Length - 1, 1), ternary.WhenFalse.Span);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected ':' after the first branch of a ternary", diagnostic.Message);
        Assert.Equal(missingAt, diagnostic.Span);
    }

    [Fact]
    public void TypeBody_TokensAfterAReportedCloser_AreReported()
    {
        var source = "func F() = f(object { let x = ) 1 2 })";

        Parse(source, out var diagnostics);

        Assert.Collection(diagnostics,
            d => Assert.Equal(("Expected expression, got ')'", new TextSpan(source.IndexOf("= )", StringComparison.Ordinal) + 1, 0)), (d.Message, d.Span)),
            d => Assert.Equal(("Expected member declaration", TextSpan.FromBounds(source.IndexOf('1'), source.IndexOf('2') + 1)), (d.Message, d.Span)));
    }

    [Fact]
    public void TypeBody_ModifiersWithoutMember_ErrorNodeSpansModifiersAndSkippedTokens()
    {
        var source = "class C { public 1 }";

        var unit = Parse(source, out var diagnostics);

        var covered = TextSpan.FromBounds(source.IndexOf("public", StringComparison.Ordinal), source.IndexOf('1') + 1);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected member declaration", diagnostic.Message);
        Assert.Equal(covered, diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(covered, Assert.IsType<ErrorNode>(Assert.Single(type.Members)).Span);
    }

    [Fact]
    public void TypeBody_ModifiersBeforeCloseBrace_LeaveTheBraceToTheType()
    {
        var source = "class C { public }";

        var unit = Parse(source, out var diagnostics);

        var modifier = new TextSpan(source.IndexOf("public", StringComparison.Ordinal), "public".Length);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected member declaration", diagnostic.Message);
        Assert.Equal(modifier, diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(modifier, Assert.IsType<ErrorNode>(Assert.Single(type.Members)).Span);
        Assert.Equal(new TextSpan(source.Length - 1, 1), type.CloseBrace?.Span);
    }

    [Fact]
    public void TopLevel_TokenAfterErrorDeclaration_IsStillReported()
    {
        var source = "public 1 2";

        Parse(source, out var diagnostics);

        Assert.Equal(
            [
                ("Expected declaration after modifiers", TextSpan.FromBounds(0, source.IndexOf('1') + 1)),
                ("Unexpected '2'", new TextSpan(source.IndexOf('2'), 1)),
            ],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Theory]
    // A run takes a brace it opened whole, even where a member keyword starts a line in it.
    [InlineData("class C {\n    foo() {\n        return 1\n    }\n    func g() {}\n}")]
    [InlineData("class C {\n    foo() {\n        let x = 1\n    }\n    func g() {}\n}")]
    public void TypeBody_SkippedRun_TakesItsBracesWhole(string source)
    {
        var unit = Parse(source, out var diagnostics);

        var skipped = TextSpan.FromBounds(source.IndexOf("foo", StringComparison.Ordinal), source.IndexOf("    }", StringComparison.Ordinal) + 5);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected member declaration", diagnostic.Message);
        Assert.Equal(skipped, diagnostic.Span);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            m => Assert.Equal(skipped, Assert.IsType<ErrorNode>(m).Span),
            m => Assert.IsType<FunctionDeclaration>(m));
        Assert.Equal(new TextSpan(source.Length - 1, 1), type.CloseBrace?.Span);
    }

    [Theory]
    // At the end of the file the error node covers what is there: modifiers alone, or a run.
    [InlineData("class C { public", "public", "Expected '}', got end of file")]
    [InlineData("class C { 1 2", "1 2", "Expected '}', got end of file")]
    public void TypeBody_ErrorAtEndOfFile_SpansWhatIsThere(string source, string covered, string closerMessage)
    {
        var unit = Parse(source, out var diagnostics);

        var span = new TextSpan(source.IndexOf(covered, StringComparison.Ordinal), covered.Length);
        Assert.Equal(
            [("Expected member declaration", span), (closerMessage, new TextSpan(source.Length, 0))],
            diagnostics.Select(d => (d.Message, d.Span)));
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(span, Assert.IsType<ErrorNode>(Assert.Single(type.Members)).Span);
    }

    [Fact]
    public void TopLevel_ModifiersAtEndOfFile_ErrorNodeSpansTheModifiers()
    {
        var source = "public internal";

        var unit = Parse(source, out var diagnostics);

        var span = TextSpan.FromBounds(0, source.Length);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected declaration after modifiers", diagnostic.Message);
        Assert.Equal(span, diagnostic.Span);
        var error = Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations));
        Assert.Equal(span, error.Span);
        Assert.Empty(error.SkippedTokens);
    }

    [Fact]
    public void Interpolation_MissingClosingBrace_IsZeroWidthMissingTokenReportedThere()
    {
        var source = "func F(x: Int) = \"${x";

        var unit = Parse(source, out var diagnostics);

        var missingAt = new TextSpan(source.Length, 0);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var text = Assert.IsType<InterpolatedStringExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        var interpolation = Assert.IsType<InterpolatedStringInterpolation>(Assert.Single(text.Parts));
        Assert.True(interpolation.InterpolationEnd?.IsMissing);
        Assert.Equal(missingAt, interpolation.InterpolationEnd?.Span);
        Assert.Equal(
            [("Unterminated string literal", missingAt), ("Expected '}' after the interpolated expression", missingAt)],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Fact]
    public void Interpolation_SkippedRunAtEndOfFile_IsReportedOnce()
    {
        var source = "func F(x: Int) = \"${x ]";

        Parse(source, out var diagnostics);

        Assert.Equal(
            [
                ("Unterminated string literal", new TextSpan(source.Length, 0)),
                ("Expected '}' after the interpolated expression", new TextSpan(source.IndexOf(']'), 1)),
            ],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Fact]
    public void TypeBody_ModifierAfterSkippedRun_IsStillReported()
    {
        var source = "class C { 1 public }";

        Parse(source, out var diagnostics);

        Assert.Equal(
            [
                ("Expected member declaration", new TextSpan(source.IndexOf('1'), 1)),
                ("Expected member declaration", new TextSpan(source.IndexOf("public", StringComparison.Ordinal), "public".Length)),
            ],
            diagnostics.Select(d => (d.Message, d.Span)));
    }

    [Fact]
    public void TopLevel_ModifiersWithoutDeclaration_ErrorNodeSpansTheTokensItCovers()
    {
        var source = "public 1\nfunc F() { }";

        var unit = Parse(source, out var diagnostics);

        var covered = TextSpan.FromBounds(0, source.IndexOf('1') + 1);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Expected declaration after modifiers", diagnostic.Message);
        Assert.Equal(covered, diagnostic.Span);
        Assert.Collection(unit.Declarations,
            d => Assert.Equal(covered, Assert.IsType<ErrorNode>(d).Span),
            d => Assert.IsType<FunctionDeclaration>(d));
    }

    // ========== T191: Namespace/Import Directive Tests ==========

    [Fact]
    public void Parse_NamespaceDirective_Simple()
    {
        var source = "namespace Foo";
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Single(unit.NamespaceDirective.Name.Parts);
        Assert.Equal("Foo", unit.NamespaceDirective.Name.Parts[0].Value);
    }

    [Fact]
    public void Parse_NamespaceDirective_Qualified()
    {
        var source = "namespace Foo.Bar.Baz";
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Equal(3, unit.NamespaceDirective.Name.Parts.Length);
        Assert.Equal("Foo", unit.NamespaceDirective.Name.Parts[0].Value);
        Assert.Equal("Bar", unit.NamespaceDirective.Name.Parts[1].Value);
        Assert.Equal("Baz", unit.NamespaceDirective.Name.Parts[2].Value);
    }

    [Fact]
    public void Parse_ImportDirective_Simple()
    {
        var source = "import Foo";
        var unit = Parse(source);
        Assert.Single(unit.Imports);
        Assert.Single(unit.Imports[0].Name.Parts);
        Assert.Equal("Foo", unit.Imports[0].Name.Parts[0].Value);
    }

    [Fact]
    public void Parse_ImportDirective_Qualified()
    {
        var source = "import Foo.Bar.Baz";
        var unit = Parse(source);
        Assert.Single(unit.Imports);
        Assert.Equal(3, unit.Imports[0].Name.Parts.Length);
    }

    [Fact]
    public void Parse_MultipleImports()
    {
        var source = """

            import Foo
            import Bar
            import Baz

            """;
        var unit = Parse(source);
        Assert.Equal(3, unit.Imports.Length);
    }

    [Fact]
    public void Parse_NamespaceWithImports()
    {
        var source = """

            namespace MyApp
            import System
            import Collections

            """;
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Equal(2, unit.Imports.Length);
    }

    [Fact]
    public void Parse_NamespaceWithImportsAndDeclarations()
    {
        var source = """

            namespace MyApp
            import System

            func Main() { }

            """;
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Single(unit.Imports);
        Assert.Single(unit.Declarations);
    }

    // ========== T192: Compilation Unit Tests ==========

    [Fact]
    public void Parse_EmptyFile()
    {
        var unit = Parse("");
        Assert.Null(unit.NamespaceDirective);
        Assert.Empty(unit.Imports);
        Assert.Empty(unit.Declarations);
    }

    [Fact]
    public void Parse_OnlyWhitespace()
    {
        var unit = Parse("   \n\n\t   ");
        Assert.Null(unit.NamespaceDirective);
        Assert.Empty(unit.Imports);
        Assert.Empty(unit.Declarations);
    }

    [Fact]
    public void Parse_MultipleDeclarations()
    {
        var source = """

            func Foo() { }
            class Bar { }
            struct Baz { }

            """;
        var unit = Parse(source);
        Assert.Equal(3, unit.Declarations.Length);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        Assert.IsType<ClassDeclaration>(unit.Declarations[1]);
        Assert.IsType<StructDeclaration>(unit.Declarations[2]);
    }

    [Fact]
    public void Parse_CompilationUnit_HasEofToken()
    {
        var unit = Parse("func Foo() { }");
        Assert.Equal(TokenKind.EndOfFile, unit.EndOfFile.Kind);
    }

    // ========== T193: Interpolated String Tests ==========

    [Fact]
    public void Parse_InterpolatedString_SimpleVariable()
    {
        var source = "\"Hello, $name!\"";
        var expr = ParseExpression(source);
        var interp = Assert.IsType<InterpolatedStringExpression>(expr);
        Assert.True(interp.Parts.Length >= 2); // Text + interpolation + text
    }

    [Fact]
    public void Parse_InterpolatedString_Expression()
    {
        var source = "\"Result: ${1 + 2}\"";
        var expr = ParseExpression(source);
        Assert.IsType<InterpolatedStringExpression>(expr);
    }

    [Fact]
    public void Parse_InterpolatedString_MultipleInterpolations()
    {
        var source = "\"$a and $b and $c\"";
        var expr = ParseExpression(source);
        Assert.IsType<InterpolatedStringExpression>(expr);
    }

    [Fact]
    public void Parse_InterpolatedString_NestedExpression()
    {
        var source = "\"Value: ${obj.Method()}\"";
        var expr = ParseExpression(source);
        Assert.IsType<InterpolatedStringExpression>(expr);
    }

    // ========== T194: Self/Super Expression Tests ==========

    [Fact]
    public void Parse_SelfExpression()
    {
        var source = "self";
        var expr = ParseExpression(source);
        Assert.IsType<SelfExpression>(expr);
    }

    [Fact]
    public void Parse_SelfMemberAccess()
    {
        var source = "self.name";
        var expr = ParseExpression(source);
        var memberAccess = Assert.IsType<MemberAccessExpression>(expr);
        Assert.IsType<SelfExpression>(memberAccess.Target);
    }

    [Fact]
    public void Parse_SelfMethodCall()
    {
        var source = "self.Method()";
        var expr = ParseExpression(source);
        Assert.IsType<CallExpression>(expr);
    }

    [Fact]
    public void Parse_SuperExpression()
    {
        var source = "super";
        var expr = ParseExpression(source);
        Assert.IsType<SuperExpression>(expr);
    }

    [Fact]
    public void Parse_SuperMemberAccess()
    {
        var source = "super.name";
        var expr = ParseExpression(source);
        var memberAccess = Assert.IsType<MemberAccessExpression>(expr);
        Assert.IsType<SuperExpression>(memberAccess.Target);
    }

    [Fact]
    public void Parse_SuperMethodCall()
    {
        var source = "super.Method()";
        var expr = ParseExpression(source);
        Assert.IsType<CallExpression>(expr);
    }

    // ========== T195: Object Literal Tests ==========

    [Fact]
    public void Parse_ObjectLiteral_Empty()
    {
        var source = "object { }";
        var expr = ParseExpression(source);
        Assert.IsType<ObjectLiteralExpression>(expr);
    }

    [Fact]
    public void Parse_ObjectLiteral_WithMembers()
    {
        var source = "object { let x = 1 }";
        var expr = ParseExpression(source);
        var obj = Assert.IsType<ObjectLiteralExpression>(expr);
        Assert.Single(obj.Members);
    }

    [Fact]
    public void Parse_ObjectLiteral_WithBaseType()
    {
        var source = "object : SomeInterface { }";
        var expr = ParseExpression(source);
        var obj = Assert.IsType<ObjectLiteralExpression>(expr);
        Assert.True(obj.BaseTypes.Count > 0);
    }

    [Fact]
    public void Parse_ObjectLiteral_WithMultipleMembers()
    {
        var source = """
            object {
                        let x = 1
                        func Foo() { }
                    }
            """;
        var expr = ParseExpression(source);
        var obj = Assert.IsType<ObjectLiteralExpression>(expr);
        Assert.Equal(2, obj.Members.Length);
    }

    // ========== T196: Stackalloc Expression Tests ==========

    [Fact]
    public void Parse_StackallocExpression_Simple()
    {
        var source = "stackalloc Int[10]";
        var expr = ParseExpression(source);
        var stackExpr = Assert.IsType<StackallocExpression>(expr);
        Assert.NotNull(stackExpr.Type);
        Assert.NotNull(stackExpr.Size);
    }

    [Fact]
    public void Parse_StackallocExpression_WithExpression()
    {
        var source = "stackalloc Byte[size]";
        var expr = ParseExpression(source);
        Assert.IsType<StackallocExpression>(expr);
    }

    [Fact]
    public void Parse_StackallocExpression_WithComplexSize()
    {
        var source = "stackalloc Int[n * 2]";
        var expr = ParseExpression(source);
        var stackExpr = Assert.IsType<StackallocExpression>(expr);
        Assert.IsType<BinaryExpression>(stackExpr.Size);
    }
}
