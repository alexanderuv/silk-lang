using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Parser recovery keeps to its rules: every token has one owner, a missing token is
/// zero-width at the end of the previous token, a construct never consumes a closer it did
/// not open, a skipped run becomes one error node, and no token gets two diagnostics.
/// </summary>
public sealed class ParserRecoveryRuleTests
{
    [Fact]
    public void MissingInitializer_LeavesTheBlocksCloseBrace()
    {
        const string source = "func Main() {\n    let x =\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected '}'", (3, 1), "}");
        var block = BodyOf(unit);
        Assert.False(block.CloseBrace.IsMissing);
        var local = Assert.IsType<LocalDeclarationStatement>(Assert.Single(block.Statements));
        var error = Assert.IsType<ErrorExpression>(local.Initializer);
        Assert.Empty(error.SkippedTokens);
        Assert.Equal(0, error.Span.Length);
    }

    [Fact]
    public void MissingCloseParen_IsAZeroWidthMissingTokenAtTheEndOfThePreviousToken()
    {
        const string source = "func Main() {\n    Foo(1\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        var endOfArgument = source.IndexOf("1\n", StringComparison.Ordinal) + 1;
        Assert.Equal("SILK1001", diagnostic.Descriptor.Id);
        Assert.Equal("Expected ')', got '}'", diagnostic.Message);
        Assert.Equal(new TextSpan(endOfArgument, 0), diagnostic.Span);

        var block = BodyOf(unit);
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(block.Statements)).Expression);
        Assert.True(call.CloseParen.IsMissing);
        Assert.Equal(TokenKind.CloseParen, call.CloseParen.Kind);
        Assert.Equal(new TextSpan(endOfArgument, 0), call.CloseParen.Span);
        Assert.Equal(TextSpan.FromBounds(source.IndexOf("Foo", StringComparison.Ordinal), endOfArgument), call.Span);
        Assert.False(block.CloseBrace.IsMissing);
    }

    [Fact]
    public void JunkInATypeBody_IsOneErrorNodeWithOneDiagnosticOverTheRun()
    {
        const string source = "class C { 123 456 }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1014", "Expected member declaration", (1, 11), "123 456");
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var error = Assert.IsType<ErrorNode>(Assert.Single(type.Members));
        Assert.Equal([TokenKind.IntegerLiteral, TokenKind.IntegerLiteral], error.SkippedTokens.Select(t => t.Kind));
        Assert.Equal(diagnostic.Span, error.Span);
        Assert.False(type.CloseBrace!.Value.IsMissing);
    }

    [Fact]
    public void JunkBetweenMembers_IsSkippedUpToTheNextMember()
    {
        const string source = "class C {\n    123 + )\n    func F() { }\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1014", "Expected member declaration", (2, 5), "123 + )");
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.IsType<ErrorNode>(type.Members[0]);
        Assert.IsType<FunctionDeclaration>(type.Members[1]);
    }

    [Fact]
    public void ModifiersWithNoMember_AreAnErrorDeclarationSpanningThem()
    {
        const string source = "class C { public }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1014", "Expected member declaration", (1, 17), "");
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var error = Assert.IsType<ErrorNode>(Assert.Single(type.Members));
        Assert.Equal(new TextSpan(source.IndexOf("public", StringComparison.Ordinal), "public".Length), error.Span);
        Assert.False(type.CloseBrace!.Value.IsMissing);
    }

    [Fact]
    public void ModifiersWithNoDeclaration_TakeTheJunkAfterThemUpToTheNextDeclaration()
    {
        const string source = "public 1 2\nfunc F() { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1013", "Expected declaration after modifiers", (1, 8), "1 2");
        var error = Assert.IsType<ErrorNode>(unit.Declarations[0]);
        Assert.Equal(new TextSpan(0, "public 1 2".Length), error.Span);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void JunkAtTopLevel_IsOneErrorNodeWithOneDiagnosticOverTheRun()
    {
        // A delimiter the run opens is skipped whole; a closer nothing opened is skipped.
        const string source = "+ ) ( 1 } ) ]\nfunc F() { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected '+'", (1, 1), "+ ) ( 1 } ) ]");
        Assert.IsType<ErrorNode>(unit.Declarations[0]);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void JunkInABlock_IsOneErrorStatementWithOneDiagnosticOverTheRun()
    {
        const string source = "func F() {\n    @ ] = )\n    G()\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected '@'", (2, 5), "@ ] = )");
        var block = BodyOf(unit);
        var error = Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(block.Statements[0]).Expression);
        Assert.Equal(4, error.SkippedTokens.Length);
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
    }

    [Fact]
    public void ACloserAnEnclosingConstructAwaits_EndsTheInnerConstruct()
    {
        // The lambda's block stops at the call's ')' rather than consuming it.
        const string source = "func F() {\n    G({ x )\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected '}', got ')'", (2, 10), "");
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(BodyOf(unit).Statements)).Expression);
        Assert.False(call.CloseParen.IsMissing);
        var lambda = Assert.IsType<LambdaExpression>(Assert.Single(call.Arguments).Expression);
        Assert.True(lambda.CloseBrace.IsMissing);
    }

    [Fact]
    public void AMissingOpener_LeavesItsCloserMissingToo()
    {
        const string source = "func F() {\n    while true\n    G()\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected '{', got 'G'", (2, 15), "");
        var statements = BodyOf(unit).Statements;
        var loop = Assert.IsType<WhileStatement>(statements[0]);
        Assert.True(loop.Body.OpenBrace.IsMissing);
        Assert.True(loop.Body.CloseBrace.IsMissing);
        Assert.Equal(loop.Body.OpenBrace.Span, loop.Body.CloseBrace.Span);
        Assert.IsType<ExpressionStatement>(statements[1]);
    }

    [Theory]
    [InlineData("class K {\n    enum E { A B }\n    func F() { }\n}", "B", 16)]
    [InlineData("class K {\n    var x: Int { get foo }\n    func F() { }\n}", "foo", 22)]
    [InlineData("class K {\n    var x: Int { get set get }\n    func F() { }\n}", "get", 26)]
    public void ListContentThatEndsEarly_IsSkippedUpToItsOwnCloser(string source, string spanned, int column)
    {
        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", $"Unexpected '{spanned}'", (2, column), spanned);
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(new TextSpan(0, source.Length), type.Span);
        Assert.Equal(2, type.Members.Length);
        Assert.IsType<FunctionDeclaration>(type.Members[1]);
    }

    [Fact]
    public void ADeclarationInAList_EndsTheListAndIsParsed()
    {
        const string source = "func F() {\n    G(1,\n        let y = 2\n    H()\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected 'let'", (3, 9), "let");
        var statements = BodyOf(unit).Statements;
        Assert.Equal(3, statements.Length);
        Assert.IsType<LocalDeclarationStatement>(statements[1]);
    }

    [Fact]
    public void AMissingCloseParenBeforeABody_LeavesTheFollowingDeclarations()
    {
        const string source = "func F(a: Int {\n    G()\n}\nfunc H() { }\nclass K { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected ')', got '{'", (1, 14), "");
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        Assert.IsType<BlockFunctionBody>(function.Body);
        Assert.Equal(3, unit.Declarations.Length);
        Assert.IsType<ClassDeclaration>(unit.Declarations[2]);
    }

    [Fact]
    public void AnOpenerWithNoCloser_DelimitsNothing()
    {
        const string source = "func F() {\n    G(a\n    H()\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected ')', got 'H'", (2, 8), "");
        Assert.Equal(2, BodyOf(unit).Statements.Length);
    }

    [Fact]
    public void AStrayWhenSeparator_TerminatesTheEntry()
    {
        const string source = "func F(x: Int) { when (x) { 1 -> ; 2 -> 3 } }";

        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected ';'", (1, 34), ";");
    }

    [Fact]
    public void ModifiersBeforeDeinit_AreAnErrorDeclaration()
    {
        const string source = "class C { public deinit { } }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1014", "Expected member declaration", (1, 17), "");
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.IsType<DeinitializerDeclaration>(type.Members[1]);
    }

    [Fact]
    public void AFunctionTypeMissingItsArrowInParentheses_TakesTheNextLinesType()
    {
        const string source = "func F(f: (Int, Int)\n    Int) { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1004", "Expected '->' for function type", (1, 21), "");
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        Assert.Null(function.Parameters.Skipped);
    }

    [Fact]
    public void ManyUnpairedClosers_DoNotHangTheParser()
    {
        var source = "func F() {\n" + string.Concat(Enumerable.Repeat("    @ ( ]\n", 20000)) + "}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        parser.Parse();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Parsing took {watch.Elapsed}.");
    }

    [Theory]
    [InlineData("func F() {\n    G(\"${ a ) }\")\n}", "Unexpected ')'", ")")]
    [InlineData("func F() {\n    let x = [\"${ a ] }\"]\n}", "Unexpected '['", "[\"${ a ] }\"]")]
    public void ACloserInsideAnInterpolation_PairsOnlyInsideIt(string source, string message, string spanned)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", message, (2, 13), spanned);
    }

    [Theory]
    [InlineData("func F() {\n    G(. x)\n}", ".", 7)]
    [InlineData("func F() {\n    G(* b)\n}", "*", 7)]
    [InlineData("func F() {\n    for i in ..<10 { }\n}", ".", 14)]
    public void AMissingOperandBeforeAnOperator_IsOneError(string source, string spanned, int column)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", $"Unexpected '{spanned}'", (2, column), spanned);
    }

    [Fact]
    public void AMissingLoopBraceBeforeLaterLines_LeavesItsCloserToTheFunction()
    {
        // The loop's '}' pairs with the function's '{', so the function's own '}' is stray.
        const string source = "func F() {\n    for i in 0..<10\n        print(i)\n    }\n}";

        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        Assert.Equal(2, diagnostics.Count);
        AssertDiagnostic(source, diagnostics[0], "SILK1001", "Expected '{', got 'print'", (2, 20), "");
    }

    [Fact]
    public void AMissingCloseParenBeforeLaterLines_PairsWithASurplusCloserThere()
    {
        // The call's '(' pairs with the surplus ')' two lines down, so the lines between are
        // skipped as the call's leftover content.
        const string source = "func F() {\n    G(a, b\n    let x = H(1)\n    print(x))\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected 'let'", (3, 5), "let x = H(1)\n    print(x)");
        Assert.Single(BodyOf(unit).Statements);
    }

    [Fact]
    public void AStringASkippedRunOpens_IsSkippedWhole()
    {
        const string source = "func F() {\n    G(1 \"${ ) }\")\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected string", (2, 9), "\"${ ) }\"");
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(BodyOf(unit).Statements)).Expression);
        Assert.False(call.CloseParen.IsMissing);
    }

    [Fact]
    public void ALexerDiagnosticOnAZeroWidthToken_LeavesTheNextTokensDiagnostic()
    {
        const string source = "func F() {\n    let a = \"\n    )\n}";

        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        Assert.Equal(2, diagnostics.Count);
        AssertDiagnostic(source, diagnostics[0], "SILK0002", "Unterminated string literal", (2, 14), "");
        AssertDiagnostic(source, diagnostics[1], "SILK1002", "Unexpected ')'", (3, 5), ")");
    }

    [Fact]
    public void ATokenMissingAfterAZeroWidthToken_IsReportedBeforeTheNextToken()
    {
        // The unterminated string's zero-width end holds the lexer's diagnostic; the missing
        // ')' after it belongs to the '}' it is missing before.
        const string source = "func F() {\n    G(\"\n}";

        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        Assert.Equal(2, diagnostics.Count);
        AssertDiagnostic(source, diagnostics[0], "SILK0002", "Unterminated string literal", (2, 8), "");
        AssertDiagnostic(source, diagnostics[1], "SILK1001", "Expected ')', got '}'", (2, 8), "");
    }

    [Fact]
    public void AnArrowWhereAWhenConditionStarts_IsSkippedAndTheEntriesAfterItParse()
    {
        const string source = "func F(x: Int) {\n    let r = when (x) {\n        1, -> 3\n        4 -> 6\n        7 -> 8\n    }\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        Assert.Equal(2, diagnostics.Count);
        AssertDiagnostic(source, diagnostics[0], "SILK1002", "Unexpected '-'", (3, 12), "->");
        var local = Assert.IsType<LocalDeclarationStatement>(Assert.Single(BodyOf(unit).Statements));
        Assert.Equal(3, Assert.IsType<WhenExpression>(local.Initializer).Entries.Length);
    }

    [Fact]
    public void ATernaryMissingItsColon_LeavesTheNextLineToTheNextStatement()
    {
        const string source = "func F() {\n    let a = c ? 1\n    b()\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1012", "Expected ':' after the first branch of a ternary", (2, 18), "");
        Assert.Equal(2, BodyOf(unit).Statements.Length);
    }

    [Fact]
    public void ATernaryMissingItsColonInParentheses_TakesTheNextLineAsItsBranch()
    {
        const string source = "func F() {\n    G(c ? 1\n        2)\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1012", "Expected ':' after the first branch of a ternary", (2, 12), "");

        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(BodyOf(unit).Statements)).Expression);
        var ternary = Assert.IsType<TernaryExpression>(Assert.Single(call.Arguments).Expression);
        Assert.Equal("2", source.Substring(ternary.WhenFalse.Span.Start, ternary.WhenFalse.Span.Length));
    }

    [Fact]
    public void AWhenMissingItsBrace_HasNoEntries()
    {
        const string source = "func F(x: Int) {\n    let a = when (x)\n    G()\n    H()\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected '{', got 'G'", (2, 21), "");
        var statements = BodyOf(unit).Statements;
        Assert.Equal(3, statements.Length);
        Assert.Empty(Assert.IsType<WhenExpression>(Assert.IsType<LocalDeclarationStatement>(statements[0]).Initializer).Entries);
    }

    [Fact]
    public void AFunctionMissingItsOpenParen_ParsesNoParameters()
    {
        const string source = "func F a: Int) { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected '(', got 'a'", (1, 7), "");
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        Assert.Empty(function.Parameters);
    }

    [Fact]
    public void AnObjectLiteralMissingItsBrace_LeavesTheNextDeclarationToTheBlock()
    {
        const string source = "func F() {\n    let o = object : B\n    func G() { }\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1012", "Expected '{' after 'object' header", (2, 23), "");

        var statements = BodyOf(unit).Statements;
        Assert.Equal(2, statements.Length);
        Assert.IsType<DeclarationStatement>(statements[1]);
    }

    [Fact]
    public void AnEnumMissingItsBrace_HasNoMembers()
    {
        const string source = "enum E\nfunc F() { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected '{', got 'func'", (1, 7), "");

        Assert.Empty(Assert.IsType<EnumDeclaration>(unit.Declarations[0]).Members);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void AccessorsMissingTheirBrace_HaveNoAccessors()
    {
        const string source = "class C {\n    subscript(i: Int): Int get set\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1001", "Expected '{', got 'get'", (2, 27), "");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var accessors = Assert.IsType<SubscriptDeclaration>(type.Members[0]).Accessors;
        Assert.Null(accessors.Getter);
        Assert.Null(accessors.Setter);
    }

    [Fact]
    public void AStatementAfterAStraySemicolon_IsParsed()
    {
        const string source = "func F() { ; b }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected ';'", (1, 12), ";");
        var statement = Assert.IsType<ExpressionStatement>(BodyOf(unit).Statements[1]);
        Assert.IsType<IdentifierExpression>(statement.Expression);
        Assert.False(BodyOf(unit).CloseBrace.IsMissing);
    }

    [Fact]
    public void ADestructuringPatternMissingItsCloseParen_LeavesTheInClause()
    {
        const string source = "func F() { for (a, b in xs { } }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1012", "Expected ')' after destructured names", (1, 21), "");
        var loop = Assert.IsType<ForStatement>(Assert.Single(BodyOf(unit).Statements));
        Assert.False(loop.InKeyword.IsMissing);
        Assert.False(loop.Body.OpenBrace.IsMissing);
    }

    [Fact]
    public void AFunctionTypeMissingItsArrow_LeavesTheNextLinesStatement()
    {
        const string source = "func F() {\n    var f: (Int, Int)\n    print(f)\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1004", "Expected '->' for function type", (2, 22), "");
        Assert.Equal(2, BodyOf(unit).Statements.Length);
    }

    [Fact]
    public void ManyUnclosedOpeners_DoNotHangTheParser()
    {
        var source = string.Concat(Enumerable.Repeat("func F(a: Int\n", 3000));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        parser.Parse();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Parsing took {watch.Elapsed}.");
    }

    [Theory]
    [InlineData("func F(a: Int public) { }", "public", 1, 15)]
    [InlineData("class C {\n    var x: Int { get public }\n}", "public", 2, 22)]
    [InlineData("func F() {\n    G(a let)\n}", "let", 2, 9)]
    [InlineData("func F() {\n    let s = \"a ${b let} c\"\n}", "let", 2, 20)]
    public void ADelimitersOwnCloser_EndsWhatItSkips(string source, string spanned, int line, int column)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", $"Unexpected '{spanned}'", (line, column), spanned);
    }

    [Fact]
    public void AnOpenerATopLevelSkippedRunNeverCloses_OpensNothing()
    {
        const string source = "@ (\nfunc F() { }\nfunc G() { }";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected '@'", (1, 1), "@ (");
        Assert.Equal(3, unit.Declarations.Length);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[2]);
    }

    [Fact]
    public void AnOpenerASkippedMemberRunNeverCloses_OpensNothing()
    {
        const string source = "class C {\n    123 (\n    func F() { }\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1014", "Expected member declaration", (2, 5), "123 (");
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.IsType<FunctionDeclaration>(type.Members[^1]);
    }

    [Theory]
    [InlineData("func F() { @ G() }", "Unexpected '@'", "@ G()")]
    [InlineData("func F() { ::x }", "Unexpected ':'", "::x")]
    public void TokensThatStartNoStatement_AreSkippedToTheEndOfTheStatement(string source, string message, string spanned)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", message, (1, 12), spanned);
    }

    [Fact]
    public void AnOpenerWhereAnExpressionStarts_IsSkippedWithItsCloser()
    {
        const string source = "func F() {\n    let a = [1, 2]\n}";

        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected '['", (2, 13), "[1, 2]");
    }

    [Theory]
    [InlineData("func F() {\n    G(a b)\n}", 2, 9, "b")]
    [InlineData("func F(a: Int b: Int) { }", 1, 15, "b: Int")]
    public void TokensLeftInAList_AreSkippedAndTheListKeepsItsCloser(string source, int line, int column, string spanned)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected 'b'", (line, column), spanned);
    }

    [Theory]
    [InlineData("func F() =\nfunc G() { }", "func")]
    [InlineData("func F() =\npublic func G() { }", "public")]
    [InlineData("func F() =\nextension E { }", "extension")]
    public void AMissingExpression_LeavesTheNextDeclarationToTheFile(string source, string next)
    {
        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", $"Unexpected '{next}'", (2, 1), next);
        Assert.Equal(2, unit.Declarations.Length);
    }

    [Theory]
    [InlineData("func F(x: Int) {\n    when (x) { 1 2 }\n}", "SILK1005", "Expected '->'", 2, 17)]
    [InlineData("class {}", "SILK1007", "Expected class name", 1, 6)]
    public void AMissingArrowOrName_IsZeroWidthAtTheEndOfThePreviousToken(
        string source, string id, string message, int line, int column)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, id, message, (line, column), "");
    }

    [Fact]
    public void AMissingInitializer_LeavesTheNextLocalToTheBlock()
    {
        const string source = "func F() {\n    let x =\n    let y = 1\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected 'let'", (3, 5), "let");
        Assert.Equal(2, BodyOf(unit).Statements.Length);
    }

    [Fact]
    public void AMissingInitializer_LeavesTheNextMemberToTheTypeBody()
    {
        const string source = "class C {\n    let x =\n    init() { }\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected 'init'", (3, 5), "init");
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.IsType<InitializerDeclaration>(type.Members[1]);
    }

    [Fact]
    public void ALabelWithNoLoop_LeavesTheBlocksCloseBrace()
    {
        const string source = "func F() {\n    a@ (x }\n";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1015", "Expected 'for', 'while', or 'do' after label, got '('", (2, 8), "(");
        Assert.False(BodyOf(unit).CloseBrace.IsMissing);
    }

    [Fact]
    public void ALabelBeforeATokenThatStartsNoExpression_LeavesItToTheBlock()
    {
        const string source = "func F() {\n    a@ let x = 1\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1015", "Expected 'for', 'while', or 'do' after label, got 'let'", (2, 8), "let");
        var statements = BodyOf(unit).Statements;
        Assert.Equal(2, statements.Length);
        Assert.IsType<ExpressionStatement>(statements[0]);
        Assert.IsType<LocalDeclarationStatement>(statements[1]);
    }

    [Fact]
    public void ALabelWithNoLoop_SkipsAStringWholeWithAStrayCloserInside()
    {
        const string source = "func F() {\n    a@ \"s ${ x ) }\"\n}";

        var (unit, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1015", "Expected 'for', 'while', or 'do' after label, got string", (2, 8), "\"");
        var error = Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(BodyOf(unit).Statements)).Expression);
        Assert.Equal(TokenKind.StringEnd, error.SkippedTokens[^1].Kind);
    }

    [Fact]
    public void ADiagnosticAlreadyAtAToken_GetsNoSecondOneThere()
    {
        // The missing argument and the missing ')' both belong to the '}'.
        const string source = "func F() {\n    G(1,\n}";

        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        var diagnostic = Assert.Single(diagnostics);
        AssertDiagnostic(source, diagnostic, "SILK1002", "Unexpected '}'", (3, 1), "}");
    }

    /// <summary>
    /// Malformed programs that exercise each recovery path. Each must keep to the rules; this
    /// theory checks the rules only, and the named tests above pin first diagnostics.
    /// </summary>
    [Theory]
    [InlineData("class C { func F() { ) } }")]
    [InlineData("class C { x { y } z }")]
    [InlineData("public 1 2")]
    [InlineData("}")]
    [InlineData(") ] }")]
    [InlineData("func F(a: Int { }")]
    [InlineData("func F() {\n    let x = )\n}")]
    [InlineData("func F() {\n    G(1, 2\n")]
    [InlineData("func F() {\n    G(1 2)\n}")]
    [InlineData("func F() {\n    a[1\n}")]
    [InlineData("func F() {\n    let x = (1 + \n}")]
    [InlineData("func F() {\n    let s = \"a ${x y} b\"\n}")]
    [InlineData("func F() {\n    let s = \"a ${x\n}")]
    [InlineData("func F() {\n    let s = \"a ${x} b\n}")]
    [InlineData("func F() {\n    let s = \"\"\"abc\n}")]
    [InlineData("func F() {\n    let f = { x, y -> x + }\n}")]
    [InlineData("func F() {\n    let f = { x -> \n}")]
    [InlineData("func F() {\n    for (a, ) in xs { }\n}")]
    [InlineData("func F() {\n    when (x) { 1, -> 2; ) }\n}")]
    [InlineData("func F(c: Bool) = c ? 1 2")]
    [InlineData("func F(c: Bool) = c ? : 2")]
    [InlineData("func F(f: (Int, Int)) { }")]
    [InlineData("func F(f: (Int) - > Int) { }")]
    [InlineData("enum E")]
    [InlineData("class C { var x: Int { get set junk } }")]
    [InlineData("class C { var x: Int { get get } }")]
    [InlineData("class C { subscript(i: Int): Int }")]
    [InlineData("extension E\nfunc F() { }")]
    [InlineData("func F() {\n    let o = object { 1 )\n}")]
    [InlineData("func F() {\n    let p = stackalloc Int 5]\n}")]
    [InlineData("func F() {\n    let p = stackalloc Int 5\n}")]
    [InlineData("class C {\n    var x: Int { get\n    func f() { }\n}")]
    [InlineData("func F() {\n    let p = stackalloc Int[5 6]\n}")]
    [InlineData("func F() { a@ (x } }")]
    [InlineData("func F() {\n    let x = (1 2)\n}")]
    [InlineData("func F(f: (Int Int) -> Int, g: (Int Int)) { }")]
    [InlineData("class C(a: Int b) { }")]
    [InlineData("class C : B(1 2) { }")]
    [InlineData("func F() {\n    when (x) { init -> 1 }\n}")]
    [InlineData("func F() {\n    let s = \"${a b}\"\n}")]
    [InlineData("func F() {\n    a@ b\n}")]
    [InlineData("func F() {\n    1 @ ; 2\n}")]
    [InlineData("func F() {\n    try { } catch e { }\n}")]
    [InlineData("namespace\nimport\nfunc F() { }")]
    [InlineData("func F() {\n    @ \"a ${ ( { ) }")]
    [InlineData("func F() {\n    a@ \"s ${ ( { ) }")]
    [InlineData("func F() {\n    let x = (1 \"${ ) }\" )\n}")]
    [InlineData("func F(a: Int b \"${ ) }\") { }")]
    [InlineData("func F() { G( \"${ a }\" \"${ ) }\" ) }")]
    [InlineData("func F() {\n    G(a@ \"s ${ x ) }\")\n}")]
    [InlineData("123 ( \"${ ) func }\" ) func F() { }")]
    [InlineData("func F() {\n    let a = \"\\q\n}")]
    [InlineData("func F() {\n    \"\n    ( \"${ a ) }\"\n}")]
    [InlineData("func F() { a[[1]] }")]
    [InlineData("func F() { x[ [ ] }")]
    [InlineData("func F() {\n    ;\n}")]
    [InlineData("func F() {\n    let a = 1;;\n}")]
    [InlineData("func F(x: Int) {\n    when (x) { ; }\n}")]
    public void MalformedProgram_KeepsToTheRecoveryRules(string source)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        Assert.NotEmpty(diagnostics);
    }

    /// <summary>
    /// Well-formed programs whose syntax holds tokens a node could drop: separators,
    /// two-token arrows, a lambda's braces and a destructuring loop's names.
    /// </summary>
    [Theory]
    [InlineData("func F() {\n    let a = 1; let b = 2;\n}")]
    [InlineData("func F() {\n    let f = { x, y -> x + y }\n    let g = { }\n    let h = { -> 1 }\n}")]
    [InlineData("func F() {\n    let r = when (x) { 1, 2 -> 3; else -> 4 }\n}")]
    [InlineData("func F() {\n    for (k, v) in pairs { }\n}")]
    [InlineData("func F(f: (Int, Int) -> Int, g: String?.() -> Int) { }")]
    [InlineData("func F(f: () -> Int = { 1 }) { }")]
    [InlineData("func F() {\n    let s = \"a ${x + 1} $y b\"\n    G() { x }\n}")]
    [InlineData("class C {\n    subscript<T>(i: Int): Int { get = i }\n}")]
    [InlineData("class C {\n    var x: Int { get private set }\n    var y: Int { private get }\n}")]
    [InlineData("class C(let a: Int) : B(a) {\n    var x: Int { get = 1 set { } }\n    init(a: Int) { }\n    subscript(i: Int): Int { get = i }\n}")]
    public void WellFormedProgram_ObeysTheRecoveryRules(string source)
    {
        var (_, diagnostics) = RecoveryRules.ParseObeyingRules(source);

        Assert.Empty(diagnostics);
    }

    private static Block BodyOf(CompilationUnit unit)
    {
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        return Assert.IsType<BlockFunctionBody>(function.Body).Block;
    }

    /// <summary>
    /// Asserts a diagnostic's ID, message, start and the source text it spans.
    /// </summary>
    private static void AssertDiagnostic(
        string source, Diagnostic diagnostic, string id, string message, (int Line, int Column) start, string spanned)
    {
        Assert.Equal(id, diagnostic.Descriptor.Id);
        Assert.Equal(message, diagnostic.Message);
        Assert.Equal(start, SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start));
        Assert.Equal(spanned, source.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
    }
}
