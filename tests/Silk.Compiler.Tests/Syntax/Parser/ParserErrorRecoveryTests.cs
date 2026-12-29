using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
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
/// Tests for coarse error recovery, which abandons a statement or declaration at its first
/// error, and for compilation units and additional expressions (T191-T196).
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

    // ========== Coarse recovery: statements and declarations are abandoned whole ==========

    /// <summary>
    /// Parses <paramref name="source"/>, asserts that it reports exactly one diagnostic,
    /// with <paramref name="message"/> over the first occurrence of <paramref name="at"/>
    /// (an empty <paramref name="at"/> is the end of the file), or at <paramref name="atOffset"/>
    /// when given, and that every token has exactly one owner.
    /// </summary>
    private static CompilationUnit ParseWithOneError(string source, string id, string message, string at, int? atOffset = null)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal(id, only.Descriptor.Id);
        Assert.Equal(message, only.Message);
        var start = atOffset ?? (at.Length == 0 ? source.Length : source.IndexOf(at, StringComparison.Ordinal));
        Assert.Equal(new TextSpan(start, at.Length), only.Span);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    private static Block BodyOf(SyntaxNode declaration)
        => Assert.IsType<BlockFunctionBody>(Assert.IsType<FunctionDeclaration>(declaration).Body).Block;

    /// <summary>
    /// Asserts that <paramref name="statement"/> was abandoned: one error over <paramref name="text"/>.
    /// </summary>
    private static void AssertAbandoned(Statement statement, string source, string text)
    {
        var error = Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(statement).Expression);
        Assert.Equal(new TextSpan(source.IndexOf(text, StringComparison.Ordinal), text.Length), error.Span);
    }

    [Fact]
    public void MissingInitializer_BeforeTheBlocksBrace_LeavesTheBraceToTheBlock()
    {
        const string source = "func Main() {\n    let x =\n}\n";

        var unit = ParseWithOneError(source, "SILK1002", "Unexpected '}'", "}");

        var block = BodyOf(Assert.Single(unit.Declarations));
        AssertAbandoned(Assert.Single(block.Statements), source, "let x =");
        Assert.Equal(source.LastIndexOf('}'), block.CloseBrace?.Span.Start);
    }

    [Fact]
    public void MissingCloseParen_BeforeTheBlocksBrace_LeavesTheBraceToTheBlock()
    {
        const string source = "func Main() {\n    G(1\n}\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected ')', got '}'", "}");

        var block = BodyOf(Assert.Single(unit.Declarations));
        AssertAbandoned(Assert.Single(block.Statements), source, "G(1");
        Assert.Equal(source.LastIndexOf('}'), block.CloseBrace?.Span.Start);
    }

    [Theory]
    [InlineData(")")]
    [InlineData("]")]
    [InlineData("* 3")]
    public void ErrorAtTheStartOfTheNextLine_ThatStartsNoStatement_BelongsToTheAbandonedStatement(string next)
    {
        // The initializer continues onto the next line, where the error is reported. The
        // token there is kept in the abandoned statement, so no statement fails at it again.
        var source = $"func Main() {{\n    let x = 1 +\n    {next}\n    G()\n}}\n";

        var unit = ParseWithOneError(source, "SILK1002", $"Unexpected '{next[0]}'", next[..1],
            source.IndexOf($"\n    {next}", StringComparison.Ordinal) + "\n    ".Length);

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, $"let x = 1 +\n    {next}");
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
    }

    [Theory]
    [InlineData("let x = F(1 2)", ".B()")]
    [InlineData("let x = F(1 2)", "?.B()")]
    [InlineData("let x = F(1 2)", "?? 3")]
    [InlineData("let x = F(1 2)", "? 1 : 2")]
    [InlineData("let x = c ? F(1 2)", ": 3")]
    [InlineData("let x = c ? F(1 2)", ".B()\n    : 3")]
    [InlineData("if F(1 2) { A() }", "else { B() }")]
    [InlineData("if F(1 2) { A() }", "else if c { B() }\n    else { C() }")]
    public void LineThatContinuesTheStatement_BelongsToTheAbandonedStatement(string first, string next)
    {
        var source = $"func Main() {{\n    {first}\n    // comment\n    {next}\n    G()\n}}\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected ')', got '2'", "2");

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, $"{first}\n    // comment\n    {next}");
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
    }

    [Fact]
    public void CatchAndFinallyOnTheirOwnLines_BelongToTheAbandonedTry()
    {
        const string statement = "try 1 { A() }\n    catch { B() }\n    finally { C() }";
        const string source = $"func Main() {{\n    {statement}\n    G()\n}}\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected '{', got '1'", "1");

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, statement);
    }

    /// <summary>
    /// A part of a <c>try</c> or <c>throw</c> that is missing or out of place is one error at its <paramref name="column"/>, and
    /// the statement after it is parsed.
    /// </summary>
    [Theory]
    [InlineData("try { F() } catch X { F() }", 21, "SILK1012", "Expected ':' after 'catch' parameter name")]
    [InlineData("try { F() } catch e { F() } finally { F() }", 21, "SILK1012", "Expected ':' after 'catch' parameter name")]
    [InlineData("try { F() } catch (e: X) { F() } catch { F() }", 19, "SILK1001", "Expected '{', got '('")]
    [InlineData("try { F() } catch (e: X) {\n    F()\n}", 19, "SILK1001", "Expected '{', got '('")]
    [InlineData("try { F() } catch let e: X { F() }", 19, "SILK1001", "Expected '{', got 'let'")]
    [InlineData("try { F() } catch e: X when c { F() }", 24, "SILK1001", "Expected '{', got 'when'")]
    [InlineData("try { F() } catch e: X when e.Code == 5 {\n    F()\n}", 24, "SILK1001", "Expected '{', got 'when'")]
    [InlineData("try { F() } catch e: X | Y { F() }", 24, "SILK1001", "Expected '{', got '|'")]
    [InlineData("try F() catch { }", 5, "SILK1001", "Expected '{', got 'F'")]
    [InlineData("catch { F() }", 1, "SILK1002", "Unexpected 'catch'")]
    [InlineData("catch e: X { F() }\nfinally { F() }", 1, "SILK1002", "Unexpected 'catch'")]
    [InlineData("finally { F() }", 1, "SILK1002", "Unexpected 'finally'")]
    [InlineData("try { } finally { } catch { }", 21, "SILK1025", "'catch' must come before 'finally'")]
    [InlineData("try { } catch { } finally { }  catch e: X { F() } finally { }", 32, "SILK1025", "'catch' must come before 'finally'")]
    [InlineData("let x = try { 1 } finally { } catch { 2 }", 31, "SILK1025", "'catch' must come before 'finally'")]
    [InlineData("try { } finally { } finally { }", 21, "SILK1026", "A 'try' can have only one 'finally' block")]
    [InlineData("throw )", 7, "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("throw while c { F() }", 7, "SILK1002", "Unexpected 'while'")]
    [InlineData("throw x = 5", 9, "SILK1002", "Unexpected '='")]
    [InlineData("try { F() }; catch { F() }", 14, "SILK1002", "Unexpected 'catch'")]
    public void BrokenPartOfTryOrThrow_IsOneError(string statement, int column, string id, string message)
    {
        var source = $"func Main() {{\n{statement}\nlet next = ;\n}}\nfunc G() {{ }}\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(2, unit.Declarations.Length);
        Assert.Collection(parser.Diagnostics,
            error =>
            {
                Assert.Equal((id, DiagnosticSeverity.Error, message), (error.Descriptor.Id, error.Severity, error.Message));
                Assert.Equal((2, column), SourceText.From(source).GetLineAndColumn(error.Span.Start));
            },
            next => Assert.Equal(source.IndexOf(";\n}\nfunc", StringComparison.Ordinal), next.Span.Start));
    }

    [Theory]
    [InlineData("let x = ; G()")]
    [InlineData("let x =\n    ; G()")]
    public void ErrorAtASemicolon_EndsTheAbandonedStatement(string line)
    {
        // The block takes the ';' as a separator, so the statement after it still parses.
        var source = $"func Main() {{\n    {line}\n}}\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal("SILK1002", only.Descriptor.Id);
        Assert.Equal("Unexpected ';'", only.Message);
        Assert.Equal(new TextSpan(source.IndexOf(';', StringComparison.Ordinal), 1), only.Span);
        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, "let x =");
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
    }

    [Fact]
    public void ErrorAtTheStartOfTheNextLine_ThatStartsAStatement_EndsTheAbandonedStatement()
    {
        const string source = "func Main() {\n    let x =\n    let y = 2\n}\n";

        var unit = ParseWithOneError(source, "SILK1002", "Unexpected 'let'", "let",
            source.IndexOf("let y", StringComparison.Ordinal));

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, "let x =");
        Assert.IsType<LocalDeclarationStatement>(block.Statements[1]);
    }

    [Fact]
    public void MissingCloseBrace_BeforeTheNextFunction_AbandonsTheFirst()
    {
        const string source = "func Foo() {\n    let x = 1\n\nfunc Bar() { }\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected '}', got end of file", "");

        Assert.Equal(new TextSpan(0, source.Length - 1), Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations)).Span);
    }

    [Fact]
    public void NullCoalescingAssignment_DoesNotExist()
        => ParseWithOneError("func F() {\n    a ??= b\n}\n", "SILK1002", "Unexpected '='", "=");

    // It is not among the lines that continue an expression.
    [Fact]
    public void LineStartingWithASafeSubscript_ContinuesNothing()
        => ParseWithOneError("func F() {\n    a\n    ?[0]\n}\n", "SILK1002", "Unexpected '?['", "?[");

    [Fact]
    public void TopLevelOperators_AreOneErrorOverTheRun()
    {
        const string source = "func Foo() { }\n!!!\nfunc Bar() { }\n";

        var unit = ParseWithOneError(source, "SILK1002", "Unexpected '!'", "!!!");

        Assert.Collection(unit.Declarations,
            declaration => Assert.IsType<FunctionDeclaration>(declaration),
            declaration => Assert.IsType<ErrorNode>(declaration),
            declaration => Assert.IsType<FunctionDeclaration>(declaration));
    }

    [Fact]
    public void MalformedExpressionBody_AbandonsTheFunction()
    {
        const string source = "func Foo() = + + +";

        var unit = ParseWithOneError(source, "SILK1002", "Unexpected end of file", "");

        Assert.Equal(new TextSpan(0, source.Length), Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations)).Span);
    }

    [Fact]
    public void UnclosedParameterLists_EachAbandonTheirFunction()
    {
        const string source = "func Foo(\nfunc Bar(\nfunc Baz() { }\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(
            [("SILK1007", "Expected parameter name", source.IndexOf("func Bar", StringComparison.Ordinal)),
             ("SILK1007", "Expected parameter name", source.IndexOf("func Baz", StringComparison.Ordinal))],
            parser.Diagnostics.Select(d => (d.Descriptor.Id, d.Message, d.Span.Start)));
        Assert.Collection(unit.Declarations,
            declaration => Assert.IsType<ErrorNode>(declaration),
            declaration => Assert.IsType<ErrorNode>(declaration),
            declaration => Assert.IsType<FunctionDeclaration>(declaration));
    }

    [Fact]
    public void MissingArrow_AbandonsTheStatement()
    {
        const string source = "func Main() {\n    let y = when (x) { 1 2 }\n    G()\n}\n";

        var unit = ParseWithOneError(source, "SILK1005", "Expected '->'", "2");

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, "let y = when (x) { 1 2 }");
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
    }

    [Theory]
    // The nullable '?' touches its type, and no ternary can start after
    // a type condition, so the '?' is where the arrow belongs.
    [InlineData("func F(x: Int) { when (x) { is Int ? -> 1 } }")]
    [InlineData("func F(x: Int) { when (x) { !is Int ? -> 1 } }")]
    [InlineData("func F(x: Int) { when (x) { is Int/*c*/? -> 1 } }")]
    public void SeparatedQuestion_AfterAWhenConditionType_IsNotPartOfTheType(string source)
        => ParseWithOneError(source, "SILK1005", "Expected '->'", "?");

    [Theory]
    // subscriptBody = "{" getter [ setter ] "}" | "{" setter [ getter ] "}": modifiers with no
    // accessor after them, or a second accessor of a kind, are where the '}' belongs.
    [InlineData("class C { subscript(): Int { get() { return 1 } public } }", "public")]
    [InlineData("class C { subscript(): Int { get() { return 1 } get() { return 2 } } }", "get() { return 2 }")]
    [InlineData("class C { subscript(): Int { set(v) { } get() { return 1 } set(v) { } } }", "set(v) { } }")]
    public void SubscriptBody_HoldsOneGetterAndOneSetter(string source, string at)
    {
        var start = source.IndexOf(at, StringComparison.Ordinal);
        var found = at.StartsWith("public", StringComparison.Ordinal) ? "public" : at[..3];

        var unit = ParseWithOneError(source, "SILK1001", $"Expected '}}', got '{found}'", found, start);

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var error = Assert.IsType<ErrorNode>(Assert.Single(type.Members));
        Assert.Equal(TextSpan.FromBounds(source.IndexOf("subscript", StringComparison.Ordinal), source.Length - 2), error.Span);
    }

    [Fact]
    public void AbandonedStatement_StopsAtTheEndOfItsLine()
    {
        const string source = "func Main() {\n    let x = * 3\n    G()\n}\n";

        var unit = ParseWithOneError(source, "SILK1002", "Unexpected '*'", "*");

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, "let x = * 3");
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
    }

    [Fact]
    public void MissingSeparator_SkipsTheRestOfTheLine()
    {
        const string source = "func Main() {\n    G() H(1 2)\n    K()\n}\n";

        var unit = ParseWithOneError(source, "SILK1006",
            "Consecutive statements on a line must be separated by ';' or a newline", "H(1 2)");

        var block = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(3, block.Statements.Length);
        AssertAbandoned(block.Statements[1], source, "H(1 2)");
    }

    [Fact]
    public void UnclosedBlocks_AtTheEndOfTheFile_ReportOneError()
    {
        const string source = "func F() {\n    if c {\n        G()\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected '}', got end of file", "");

        var error = Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations));
        Assert.Equal(TextSpan.FromBounds(0, source.LastIndexOf(')') + 1), error.Span);
    }

    /// <summary>
    /// Asserts that a string cut off at the end of its line, where it is reported, is the
    /// only error in <paramref name="source"/>.
    /// </summary>
    private static CompilationUnit ParseWithOneCutOffString(string source, string line)
        => ParseWithOneError(source, "SILK0002", "Unterminated string literal", "",
            source.IndexOf(line, StringComparison.Ordinal) + line.Length);

    [Theory]
    [InlineData("let s = \"${ { 1 2 } }\"", "2", "SILK1006")]
    [InlineData("let s = \"${ 1 2 }\"", "2", "SILK1001")]
    [InlineData("G(\"${ ) }\")", ") }", "SILK1002")]
    [InlineData("let s = \"${ ] ( { ) } }\"", "]", "SILK1002")]
    public void ErrorInsideAClosedInterpolation_LeavesTheRestOfTheString(string line, string at, string id)
    {
        // Only the interpolation the error is in ends there, never the block around the string.
        var source = $"func Main() {{\n    {line}\n    G()\n}}\n";
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        var unit = parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal(id, only.Descriptor.Id);
        Assert.Equal(source.IndexOf(at, StringComparison.Ordinal), only.Span.Start);
        Assert.Equal(2, BodyOf(Assert.Single(unit.Declarations)).Statements.Length);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
    }

    [Theory]
    [InlineData("class C {\n    let s = \"${ 1 func }\"\n    func g() { }\n}\n")]
    [InlineData("class C {\n    let s = \"${ ] ( { ) } }\"\n    func g() { }\n}\n")]
    public void FailedMember_SkipsTheStringItsErrorIsIn(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        var unit = parser.Parse();

        Assert.Single(parser.Diagnostics);
        var members = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Equal(2, members.Length);
        Assert.IsType<ErrorNode>(members[0]);
        Assert.IsType<FunctionDeclaration>(members[1]);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
    }

    [Fact]
    public void FailedDeclaration_SkipsItsBody_AndTheNextDeclarationParses()
    {
        const string source = "func F(a: Int b: Int) { G() }\nfunc H() { }\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected ')', got 'b'", "b");

        Assert.Equal(2, unit.Declarations.Length);
        var error = Assert.IsType<ErrorNode>(unit.Declarations[0]);
        Assert.Equal(new TextSpan(0, "func F(a: Int b: Int) { G() }".Length), error.Span);
        Assert.Equal(15, error.SkippedTokens.Length);
        Assert.Equal("H", Assert.IsType<FunctionDeclaration>(unit.Declarations[1]).Name.Value);
    }

    [Fact]
    public void FailedDeclaration_InsideItsBody_StopsAfterTheBodysBrace()
    {
        const string source = "enum E { A, 1 }\nfunc G() { }\n";

        var unit = ParseWithOneError(source, "SILK1007", "Expected enum member name", "1");

        Assert.Equal(2, unit.Declarations.Length);
        Assert.Equal(new TextSpan(0, "enum E { A, 1 }".Length), Assert.IsType<ErrorNode>(unit.Declarations[0]).Span);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void ModifiersWithoutADeclaration_ErrorSpansTheTokensItHolds()
    {
        const string source = "public 123\nfunc G() { }\n";

        var unit = ParseWithOneError(source, "SILK1013", "Expected declaration after modifiers", "123");

        Assert.Equal(2, unit.Declarations.Length);
        var error = Assert.IsType<ErrorNode>(unit.Declarations[0]);
        Assert.Equal(new TextSpan(0, "public 123".Length), error.Span);
        Assert.Equal(["public", "123"], error.SkippedTokens.Select(token => source[token.Span.Start..token.Span.End]));
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void FailedDeclaration_StopsAtAnImport()
    {
        // The import is misplaced too, but only one error is reported where both are.
        const string source = "func f(\nimport X\nfunc g() {}\n";

        var unit = ParseWithOneError(source, "SILK1007", "Expected parameter name", "import");

        Assert.Equal("X", Assert.Single(unit.Imports).Name.FullName);
        Assert.Equal(2, unit.Declarations.Length);
        Assert.Equal(new TextSpan(0, "func f(".Length), Assert.IsType<ErrorNode>(unit.Declarations[0]).Span);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void FailedImport_StopsAtTheNextImport()
    {
        const string source = "import A.\nimport B\nfunc g() {}\n";

        var unit = ParseWithOneError(source, "SILK1011", "Expected identifier after '.'", "import",
            source.IndexOf("import B", StringComparison.Ordinal));

        Assert.Equal("B", Assert.Single(unit.Imports).Name.Parts[0].Value);
        Assert.Equal(2, unit.Declarations.Length);
        Assert.Equal(new TextSpan(0, "import A.".Length), Assert.IsType<ErrorNode>(unit.Declarations[0]).Span);
    }

    [Fact]
    public void TopLevelTokensThatStartNoDeclaration_AreOneErrorOverTheRun()
    {
        const string source = "123 456\nfunc G() { }\n";

        var unit = ParseWithOneError(source, "SILK1002", "Unexpected '123'", "123 456");

        Assert.Equal(2, unit.Declarations.Length);
        Assert.Equal(2, Assert.IsType<ErrorNode>(unit.Declarations[0]).SkippedTokens.Length);
    }

    [Theory]
    [InlineData("enum A let N: Int, let M: Int { B }")]
    [InlineData("enum A: Int let N: Int, let M: Int) { B }")]
    [InlineData("extension A let N: Int, let M: Int) { func F() { } }")]
    public void ParametersWhereTheBodyOfATypeIsDue_AreOneErrorNodeWithTheBody(string declaration)
    {
        var unit = ParseWithOneError($"{declaration}\nfunc G() {{ }}", "SILK1001", "Expected '{', got 'let'", "let");

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal(new TextSpan(0, declaration.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("class A(let N Int)\n{\n    func F() { }\n}")]
    [InlineData("class A(let N Int = F({ 1 }))\n{\n    init { }\n}")]
    [InlineData("func X(Int n)\n{\n    G()\n}")]
    [InlineData("private func X<T>(Int n): Int where T : A\n{\n    return 1\n}")]
    [InlineData("private X(Int n)\n{\n    G()\n}")]
    [InlineData("func X(\n    Int n,\n    Int m = 1\n)\n{\n    G()\n}")]
    [InlineData("func X(f: () -> Unit = { }, Int n)\n{\n    G()\n}")]
    [InlineData("func X n: Int = 1, m: Int)\n{\n    G()\n}")]
    [InlineData("func X(Int n) // Not yet its body.\n\n{\n    G()\n}")]
    [InlineData("func X(Int n)\n{\n    let let\n}")]
    [InlineData("func X(Int n) =\n{\n    G()\n}")]
    [InlineData("func X(Int n) =>\n{\n    G()\n}")]
    [InlineData("func X(n: Int): Int =>\n{\n    G()\n}")]
    [InlineData("class A(let N Int), f: () -> Int =\n{ 1 })\n{\n    init { }\n}")]
    [InlineData("func X f: () -> Int =\n{ 1 })\n{\n    G()\n}")]
    [InlineData("func X f: () -> Int =\n{ 1 }, Int n)\n{\n    G()\n}")]
    [InlineData("func X\n{\n    G()\n}")]
    [InlineData("func\n{\n    G()\n}")]
    public void BodyOnTheLineAfterABrokenHeaderInABlock_BelongsToTheDeclaration(string declaration)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"func F() {{\n{declaration}\nG()\n}}")));
        var statements = BodyOf(Assert.Single(parser.Parse().Declarations)).Statements;

        Assert.Single(parser.Diagnostics);
        Assert.Equal(2, statements.Length);
        Assert.Equal(declaration.Length, statements[0].Span.Length);
    }

    /// <summary>
    /// The declaration after the header is an error statement of its own, and the body belongs to it.
    /// </summary>
    [Theory]
    [InlineData("class A ", "let N: Int")]
    [InlineData("class A ", "let N: Int = 1")]
    [InlineData("struct A ", "private Int N = 1")]
    [InlineData("class A ", "func F()")]
    [InlineData("let a = 1 ", "func X(Int n)")]
    [InlineData("let a = 1 ", "class A N: Int)")]
    public void BodyOnTheLineAfterTwoDeclarationsInABlock_BelongsToTheSecond(string first, string second)
    {
        var source = $"func F() {{\n{first}{second}\n{{\n    G()\n}}\nG()\n}}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var statements = BodyOf(Assert.Single(parser.Parse().Declarations)).Statements;

        Assert.Single(parser.Diagnostics);
        Assert.Equal(3, statements.Length);
        AssertAbandoned(statements[1], source, $"{second}\n{{\n    G()\n}}");
    }

    /// <summary>
    /// The error is at the last <paramref name="at"/> up to the <c>{</c>. The block belongs to the statement, as it does with its
    /// <c>{</c> on the line of the header.
    /// </summary>
    [Theory]
    [InlineData("try\n{\n    F()\n}\ncatch (e: E)", "Expected '{', got '('", "(")]
    [InlineData("try\n{\n    F()\n}\ncatch (E e)", "Expected '{', got '('", "(")]
    [InlineData("try\n{\n    F()\n}\ncatch (E)", "Expected '{', got '('", "(")]
    [InlineData("try\n{\n    F()\n}\ncatch let e: E", "Expected '{', got 'let'", "let")]
    [InlineData("try\n{\n    F()\n}\ncatch e: E | D", "Expected '{', got '|'", "|")]
    [InlineData("try\n{\n    F()\n}\ncatch E", "Expected ':' after 'catch' parameter name", "{", "SILK1012")]
    [InlineData("try\n{\n    F()\n}\nfinally e: E", "Expected '{', got 'e'", "e")]
    [InlineData("try\n{\n    F()\n}\nfinally\n{\n    F()\n}\nfinally", "A 'try' can have only one 'finally' block", "finally", "SILK1026")]
    [InlineData("try\n{\n    F()\n}\nfinally\n{\n    F()\n}\ncatch e: E", "'catch' must come before 'finally'", "catch", "SILK1025")]
    [InlineData("catch e: E", "Unexpected 'catch'", "catch", "SILK1002")]
    [InlineData("finally", "Unexpected 'finally'", "finally", "SILK1002")]
    [InlineData("else", "Unexpected 'else'", "else", "SILK1002")]
    [InlineData("while a 5", "Expected '{', got '5'", "5")]
    [InlineData("while a do", "Expected '{', got 'do'", "do")]
    [InlineData("if a b", "Expected '{', got 'b'", "b")]
    [InlineData("if a)", "Expected '{', got ')'", ")")]
    [InlineData("if a if b 5", "Expected '{', got 'if'", "if")]
    [InlineData("let x = if a 5", "Expected '{', got '5'", "5")]
    [InlineData("if a\n{\n    F()\n}\nelse 5", "Expected '{', got '5'", "5")]
    [InlineData("for (i in a)", "Expected ')' after destructured names", "in", "SILK1012")]
    [InlineData("when a 5", "Expected '{', got '5'", "5")]
    public void BlockOnTheLineAfterABrokenHeader_BelongsToTheStatement(string header, string message, string at, string id = "SILK1001")
    {
        AssertTakesBlocks("{\n    F()\n}");

        // So do the clauses after it.
        AssertTakesBlocks("{\n    F()\n}\nfinally\n{\n    F()\n}");
        AssertTakesBlocks("{\n    F()\n}\nelse\n{\n    F()\n}");

        void AssertTakesBlocks(string blocks)
        {
            const string start = "func Main() {\n";
            var source = $"{start}{header}\n{blocks}\nG()\n}}";
            var error = start.Length + $"{header}\n{{".LastIndexOf(at, StringComparison.Ordinal);

            var statements = BodyOf(Assert.Single(ParseWithOneError(source, id, message, at, error).Declarations)).Statements;

            Assert.Equal(2, statements.Length);
            AssertAbandoned(statements[0], source, $"{header}\n{blocks}");
            Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(statements[1]).Expression);
        }
    }

    [Theory]
    [InlineData("class A\nlet N: Int = 1", typeof(ClassDeclaration), typeof(PropertyDeclaration))]
    [InlineData("class A(let M: Int)\nprivate let N: Int = 1", typeof(ClassDeclaration), typeof(PropertyDeclaration))]
    [InlineData("class A { }; let N: Int = 1", typeof(ClassDeclaration), typeof(PropertyDeclaration))]
    public void DeclarationAfterACompleteType_LeavesBoth(string declarations, params Type[] expected)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(declarations)));
        var unit = parser.Parse();

        Assert.Empty(parser.Diagnostics);
        Assert.Equal(expected, unit.Declarations.Select(static node => node.GetType()));
    }

    [Fact]
    public void TypeBodyTokensThatStartNoMember_AreOneErrorOverTheRun()
    {
        const string source = "class C { 123 456 }";

        var unit = ParseWithOneError(source, "SILK1014", "Expected member declaration", "123 456");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var error = Assert.IsType<ErrorNode>(Assert.Single(type.Members));
        Assert.Equal(new TextSpan(10, 7), error.Span);
        Assert.Equal(2, error.SkippedTokens.Length);
        Assert.Equal(source.Length - 1, type.CloseBrace?.Span.Start);
    }

    [Fact]
    public void TypeBodyRun_BetweenMembers_LeavesTheMembersAroundIt()
    {
        const string source = "class C {\n    func f() { }\n    123 (4,\n 5) 6\n    func g() { }\n}";

        var unit = ParseWithOneError(source, "SILK1014", "Expected member declaration", "123 (4,\n 5) 6");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            member => Assert.IsType<FunctionDeclaration>(member),
            member => Assert.IsType<ErrorNode>(member),
            member => Assert.IsType<FunctionDeclaration>(member));
    }

    [Theory]
    [InlineData("object O { }")]
    [InlineData("public object O { }")]
    [InlineData("extension Int { }")]
    [InlineData("extension\n    Int { }")]
    public void FailedMember_SkipsToANestedObjectOrExtension(string next)
    {
        var source = $"class C {{\n    func f(a) {{ }}\n    {next}\n}}";

        var unit = ParseWithOneError(source, "SILK1012", "Expected ':' after parameter name", ")");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            member => Assert.IsType<ErrorNode>(member),
            member => Assert.True(member is ObjectDeclaration or ExtensionDeclaration));
    }

    [Fact]
    public void FailedMember_SkipsToTheNextMember()
    {
        const string source = "class C {\n    func f(a) { }\n    func g() { }\n}";

        var unit = ParseWithOneError(source, "SILK1012", "Expected ':' after parameter name", ")");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        Assert.Collection(type.Members,
            member => Assert.Equal(new TextSpan(14, "func f(a) { }".Length), Assert.IsType<ErrorNode>(member).Span),
            member => Assert.IsType<FunctionDeclaration>(member));
    }

    [Theory]
    [InlineData("struct S : { func F() { } }", "{", 11)]
    [InlineData("struct S(let X: Int) : A, { func F() { } }", "{", 26)]
    [InlineData("struct S : A, , B { }", ",", 14)]
    [InlineData("struct S<T> : where T : A { }", "where", 14)]
    [InlineData("struct S : A, where T : A { }", "where", 14)]
    [InlineData("class C : { func F() { } }", "{", 10)]
    [InlineData("class C : A(1), { func F() { } }", "{", 16)]
    [InlineData("object O : { }", "{", 11)]
    [InlineData("object O : A, { }", "{", 14)]
    [InlineData("interface I : { }", "{", 14)]
    [InlineData("interface I : { func F() }", "{", 14)]
    [InlineData("interface I : A, { }", "{", 17)]
    public void MissingBaseType_IsOneError(string declaration, string at, int atOffset)
    {
        var unit = ParseWithOneError($"{declaration}\nfunc G() {{ }}", "SILK1003", $"Expected type, got '{at}'", at, atOffset);

        Assert.Collection(unit.Declarations,
            declaration => Assert.IsType<ErrorNode>(declaration),
            declaration => Assert.IsType<FunctionDeclaration>(declaration));
    }

    [Theory]
    [InlineData("struct S :")]
    [InlineData("struct S : A,")]
    [InlineData("interface I :")]
    [InlineData("interface I : A,")]
    public void MissingBaseType_AtTheEndOfTheFile_IsOneError(string source)
        => ParseWithOneError(source, "SILK1003", "Expected type, got end of file", "");

    /// <summary>
    /// An interface cannot delegate to another object, so <c>by</c> is a syntax error there.
    /// </summary>
    [Fact]
    public void DelegationOfAnInterface_IsASyntaxError()
        => ParseWithOneError("interface I : A by b { }\nfunc G() { }", "SILK1002", "Unexpected 'by'", "by b { }", 16);

    [Theory]
    [InlineData("struct A(let X: Int, let Y Int, let Z: Int)", "SILK1012", "Expected ':' after parameter name", "Int", 27)]
    [InlineData("class A(let X Int, var Y: Int, private let Z: Int) : B(1) { let P: Int = 1 }", "SILK1012", "Expected ':' after parameter name", "Int", 14)]
    [InlineData("public struct A<T>(let X Int,\nvar Y: Int) { let P: Int = 1 }", "SILK1012", "Expected ':' after parameter name", "Int", 25)]
    [InlineData("struct T(a: ref Int, let B: Int)", "SILK1003", "Expected type, got 'ref'", "ref", 12)]
    // A missing comma.
    [InlineData("struct A(\nlet X: Int\nlet Y: Int\n)", "SILK1001", "Expected ')', got 'let'", "let", 21)]
    // A keyword where the name is due.
    [InlineData("struct A(let class Int, let Y: Int)", "SILK1007", "Expected parameter name", "class", 13)]
    [InlineData("struct A(let X: Int, struct Y: Int, let Z: Int)", "SILK1007", "Expected parameter name", "struct", 21)]
    [InlineData("struct A(let X: Int, func Sum(): Int = X + Y)", "SILK1007", "Expected parameter name", "func", 21)]
    [InlineData("struct A(let X Int, let P: Any = Foo.class to 1, let Z: Int)", "SILK1012", "Expected ':' after parameter name", "Int", 15)]
    [InlineData("struct A(let X Int,\nextension: Int, infix: Int, let O: Any = object { let N = 1 })", "SILK1012", "Expected ':' after parameter name", "Int", 15)]
    // Brackets that the default value opened before the error.
    [InlineData("struct A(let X: Int = F(1 2), let Y: Int)", "SILK1001", "Expected ')', got '2'", "2", 26)]
    [InlineData("struct A(let X: Int = when 1 { 1 2 }, let Y: Int) { let P: Int = 1 }", "SILK1005", "Expected '->'", "2", 33)]
    public void FailedConstructorParameter_SkipsTheRestOfTheParentheses(string declaration, string id, string message, string at, int atOffset)
    {
        var unit = ParseWithOneError($"{declaration}\nlet z = 1", id, message, at, atOffset);

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal(new TextSpan(0, declaration.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    [Theory]
    [InlineData("struct A(let X Int, let Y: Int")]
    [InlineData("struct A(let X Int = F(1, [2], let Y: Int")]
    [InlineData("struct A(let X Int { let P: Int = 1 }")]
    public void FailedConstructorWithoutACloseParen_EndsAtTheNextDeclaration(string declaration)
    {
        var unit = ParseWithOneError($"{declaration}\npublic func G() {{ }}", "SILK1012", "Expected ':' after parameter name", "Int");

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal(new TextSpan(0, declaration.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("struct A(let X Int, let Y: Int)\nlet z = 1", typeof(PropertyDeclaration))]
    [InlineData("struct A(let X Int, let Y: Int\nfunc F() { }", typeof(FunctionDeclaration))]
    [InlineData("struct A(let X Int, let Y: Int")]
    public void FailedConstructorOfAMember_LeavesTheMembersAfterIt(string members, params Type[] after)
    {
        var unit = ParseWithOneError($"class C {{ {members} }}\nfunc G() {{ }}", "SILK1012", "Expected ':' after parameter name", "Int");

        Assert.Equal(2, unit.Declarations.Length);
        var type = Assert.IsType<ClassDeclaration>(unit.Declarations[0]);
        Assert.Equal([typeof(ErrorNode), .. after], type.Members.Select(static member => member.GetType()));
    }

    /// <summary>
    /// What follows the <c>{ ... }</c> body of a type whose primary constructor has no <c>)</c> is no parameter.
    /// </summary>
    [Theory]
    [InlineData("class P(y: Int {\n}")]
    [InlineData("class P(y: Int { }")]
    [InlineData("class P(let y: Int\n{\n    let Z: Int = 1\n    func F() { G(1) }\n}")]
    [InlineData("struct P(y: Int { let Z: Int = 1 }")]
    [InlineData("class P(y: Int, {\n}")]
    [InlineData("class P(y: (Int {\n}")]
    [InlineData("class P(y: Int : B(1) {\n}")]
    [InlineData("class P(y: Int = F(1) {\n}")] // The body reads as a trailing lambda.
    [InlineData("class P(y: Int { };")]
    [InlineData("class P(y: Int {\n}\nfoo")]
    public void ConstructorWithoutACloseParen_IsNoLongerOpenAfterTheBody(string type)
    {
        foreach (var next in (string[])["let X: Int = 1", "private var X: Int = 1"])
        {
            AssertKept($"{type}\n{next}\nfunc G() {{ }}", static unit => unit.Declarations);
            AssertKept($"class C {{\n{type}\n{next}\ninit(a: Int) {{ }}\n}}",
                static unit => Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members);
        }

        void AssertKept(string source, Func<CompilationUnit, ImmutableArray<SyntaxNode>> siblings)
        {
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

            var unit = parser.Parse();

            Assert.Single(parser.Diagnostics);
            Assert.Collection(siblings(unit),
                abandoned => Assert.Equal(type, source.Substring(Assert.IsType<ErrorNode>(abandoned).Span.Start, abandoned.Span.Length)),
                next => Assert.IsType<PropertyDeclaration>(next),
                last => Assert.IsNotType<ErrorNode>(last));
        }
    }

    /// <summary>
    /// The braces of a default value are not the body of the type, so a parameter after them starts no member.
    /// </summary>
    [Theory]
    [InlineData("class P(y Int, f: F = { 1 },\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = { 1 }\n, let g: F = { 1 }\n,\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = if a { 1 }\nelse { 2 },\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = { 1 }\n+ 2,\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = G([{ 1 }\n], { 2 }\n),\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = \"${G { 1 }}\",\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = { 1 } g: F,\nlet z: Int) { }")]
    [InlineData("class P(y Int, f: F = { 1 }\ng: F,\nlet z: Int) { }")]
    public void BracesInAFailedConstructor_AreNoBody_WhenTheListGoesOn(string type)
    {
        var unit = ParseWithOneError($"{type}\nlet X: Int = 1", "SILK1012", "Expected ':' after parameter name", "Int");

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal(new TextSpan(0, type.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    /// <summary>
    /// A missing <c>,</c> after a default value that ends in a <c>}</c> is one error: the <c>)</c> of the
    /// list follows, so the braces are not the body of the type.
    /// </summary>
    [Theory]
    [InlineData("let f: F = { 1 }\n", "let z: Int")]
    [InlineData("let f: F = { 1 }\n", "let z: Int,\nlet w: Int = G(1)\n")]
    [InlineData("let f: F = { 1 }\n", "private let z: Int = 1,\nvar w: F = { 2 }")]
    [InlineData("let f: F = { 1 }\n", "z: Int,\nlet w: Int")]
    [InlineData("f: Int = if true { 1 } else { 2 }\n", "var z: Int")]
    [InlineData("f: Int = when 1 { else -> 1 }\n", "let z: Int")]
    [InlineData("f: F = g.map { 1 }\n", "let z: Int")]
    [InlineData("f: F = { 1 }", ";\nlet z: Int")]
    [InlineData("f: F = { 1 } ", "let z: Int")]
    [InlineData("f: F = { 1 }\n", "let g: F = { 2 }\nlet z: Int")]
    public void MissingCommaAfterADefaultValueInBraces_StartsNoMember(string before, string after)
    {
        var type = $"class P({before}{after}) {{\nfunc F(): Int = 1\n}}";
        var source = $"class C {{\n{type}\nlet X: Int = 1\n}}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(source.IndexOf(after, StringComparison.Ordinal), Assert.Single(parser.Diagnostics).Span.Start);
        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            abandoned => Assert.Equal(type, source.Substring(Assert.IsType<ErrorNode>(abandoned).Span.Start, abandoned.Span.Length)),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    [Theory]
    [InlineData("foo(", "SILK1014", "Expected member declaration", "foo(")]
    [InlineData("foo[1, (2", "SILK1014", "Expected member declaration", "foo[1, (2")]
    [InlineData("foo(1, [2)", "SILK1014", "Expected member declaration", "foo(1, [2)")]
    [InlineData("foo((1)", "SILK1014", "Expected member declaration", "foo((1)")]
    [InlineData("func ( { }", "SILK1007", "Expected function name", "(")]
    [InlineData("func (x: Int { }", "SILK1007", "Expected function name", "(")]
    [InlineData("func (let x: Int { }", "SILK1007", "Expected function name", "(")]
    [InlineData("foo(1, [\nlet x: Int\n]", "SILK1014", "Expected member declaration", "foo(1, [\nlet x: Int\n]")]
    [InlineData("func (x: Int {\n    let y = 1\n}", "SILK1007", "Expected function name", "(")]
    [InlineData("let [ : Int", "SILK1007", "Expected property name", "[")]
    [InlineData("let ( : Int = 1", "SILK1007", "Expected property name", "(")]
    public void BracketThatNeverCloses_InAFailedMember_LeavesTheMembersAfterIt(string member, string id, string message, string at)
    {
        var source = $"class C {{\n{member}\nlet P: Int = G(1)\nprivate func F() {{ }}\n}}\nfunc G() {{ }}";

        var unit = ParseWithOneError(source, id, message, at);

        Assert.Equal(2, unit.Declarations.Length);
        Assert.Collection(Assert.IsType<ClassDeclaration>(unit.Declarations[0]).Members,
            abandoned => Assert.Equal(new TextSpan("class C {\n".Length, member.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    /// <summary>
    /// Without an extra <c>}</c>, the one after a statement without its <c>{</c> closes the body around it.
    /// </summary>
    [Theory]
    [InlineData("if a Print(1)")]
    [InlineData("if a\n        Print(1)")]
    [InlineData("while a Print(1)")]
    [InlineData("if a Print(1) else Print(2)")]
    public void StatementWithoutItsBraces_LeavesTheBodyItsCloseBrace(string statement)
    {
        foreach (var member in (string[])[$"func F() {{\n    {statement}\n    }}", $"func F() {{ {statement} }}"])
        {
            var source = $"class C {{\n    {member}\n    func G() {{ }}\n}}";
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

            var unit = parser.Parse();

            Assert.Single(parser.Diagnostics);
            Assert.Equal([member.Length, "func G() { }".Length], MembersOf(Assert.Single(unit.Declarations)).Select(static member => member.Span.Length));
        }
    }

    [Theory]
    [InlineData("if a Print(1) }\n", "")]
    [InlineData("if a\n", "}\n")]
    [InlineData("if a\nPrint(1)\n} else\n", "}\n")]
    [InlineData("if a ", "}")]
    [InlineData("if a Print(( ", "}")]
    [InlineData("when a\n1 -> 2\n", "}\n")]
    [InlineData("when a 1,\n", "")]
    public void ManyStatementsWithAMissingOpenBrace_TakeLinearTime(string statement, string end)
    {
        // Reading the statements from the first one again at each '}' takes minutes.
        const int Count = 50_000;
        var source = $"func F() {{\n{string.Concat(Enumerable.Repeat(statement, Count))}{string.Concat(Enumerable.Repeat(end, Count))}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source))).Parse();

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    private static ImmutableArray<SyntaxNode> MembersOf(SyntaxNode declaration) => declaration switch
    {
        TypeDeclaration type => type.Members,
        ObjectDeclaration type => type.Members,
        ExtensionDeclaration type => type.Members,
        _ => throw new ArgumentException($"A {declaration.GetType().Name} has no members.", nameof(declaration)),
    };

    [Theory]
    [InlineData("foo(", "SILK1002", "Unexpected 'foo'", "foo(")]
    [InlineData("func ( { }", "SILK1007", "Expected function name", "(")]
    [InlineData("let [ : Int", "SILK1007", "Expected property name", "[")]
    public void BracketThatNeverCloses_InAFailedDeclaration_LeavesTheDeclarationsAfterIt(string declaration, string id, string message, string at)
    {
        var unit = ParseWithOneError($"{declaration}\nlet z = G(1)\nfunc Main() {{ }}", id, message, at);

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal(new TextSpan(0, declaration.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    [Theory]
    [InlineData("foo(\nfunc F() { G(1)) }\nfunc Main() { }")]
    [InlineData("class C {\nfoo(\nfunc F() { G(1)) }\n}\nfunc Main() { }")]
    public void StrayCloserInALaterBody_ClosesNoBracketBeforeIt(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(
            [source.IndexOf("foo", StringComparison.Ordinal), source.IndexOf("))", StringComparison.Ordinal) + 1],
            parser.Diagnostics.Select(static d => d.Span.Start));
        var siblings = unit.Declarations[0] is ClassDeclaration type ? type.Members : unit.Declarations;
        Assert.IsType<ErrorNode>(siblings[0]);
        Assert.IsType<FunctionDeclaration>(siblings[1]);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[^1]);
    }

    [Theory]
    [InlineData("foo(\nlet x: Int,\nfunc F() { }\n)", "SILK1014", "Expected member declaration", "foo(\nlet x: Int,\nfunc F() { }\n)")]
    [InlineData("foo([\nlet x: Int\n)", "SILK1014", "Expected member declaration", "foo([\nlet x: Int\n)")]
    [InlineData("func (\nvar x: Int\n) { }", "SILK1007", "Expected function name", "(")]
    public void BracketThatCloses_InAFailedMember_IsSkippedWhole(string member, string id, string message, string at)
    {
        var unit = ParseWithOneError($"class C {{\n{member}\nlet P: Int = 1\n}}", id, message, at);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            abandoned => Assert.Equal(new TextSpan("class C {\n".Length, member.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    [Theory]
    [InlineData("init(a Int, class: Int) { }")]
    [InlineData("func M(a Int, func: Int) { }")]
    public void KeywordAsAParameterNameAfterABrokenParameter_StartsNoMember(string member)
    {
        var unit = ParseWithOneError($"class C {{\n{member}\nvar P: Int = 1\n}}", "SILK1012", "Expected ':' after parameter name", "Int");

        Assert.Collection(MembersOf(Assert.Single(unit.Declarations)),
            abandoned => Assert.Equal(member.Length, Assert.IsType<ErrorNode>(abandoned).Span.Length),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    [Theory]
    [InlineData("init(", "var a: Int", ") { }")]
    [InlineData("init(", "var a: Int, let b: Int", ") { }")]
    [InlineData("init(\n", "var a: Int,\nlet b: Int", "\n) { }")]
    [InlineData("init(", "private var a: Int", ") { }")]
    [InlineData("init(x: Int, ", "var a: Int = F(1)", ") { }")]
    [InlineData("init(", "private a: Int", ") { }")]
    [InlineData("func M(", "let a: Int", "): Int = a")]
    [InlineData("func M(\n", "let a: Int", "\n): Int {\n    return a\n}")]
    [InlineData("func M(vararg ", "let a: Int", ") { }")]
    [InlineData("subscript(", "let i: Int", "): Int { get() = i }")]
    [InlineData("var X: Int get() = 1 set(", "var v", ") { }")]
    public void LetOrVarOnAParameter_IsOneError_AndDeclaresNoProperty(string before, string parameters, string after)
    {
        var member = before + parameters + after;

        var unit = ParseWithOneError(
            $"class C {{\n{member}\nvar P: Int = 1\n}}", "SILK1007", "Expected parameter name",
            parameters.Split(' ')[0], "class C {\n".Length + before.Length);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            abandoned => Assert.Equal(new TextSpan("class C {\n".Length, member.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    [Theory]
    [InlineData("func F(let a: Int, var b: Int): Int = a")]
    [InlineData("func F(\n    let a: Int\n) { }")]
    public void LetOrVarOnAParameterOfATopLevelFunction_IsOneError_AndDeclaresNoProperty(string declaration)
    {
        var unit = ParseWithOneError($"{declaration}\nvar P: Int = 1", "SILK1007", "Expected parameter name", "let");

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal(new TextSpan(0, declaration.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next));
    }

    [Theory]
    [InlineData("func M(", "SILK1007", "Expected parameter name", "var")]
    [InlineData("func M(a: Int", "SILK1001", "Expected ')', got 'var'", "var")]
    [InlineData("func M(a Int { }", "SILK1012", "Expected ':' after parameter name", "Int")]
    [InlineData("func M(a Int { F(1)) }", "SILK1012", "Expected ':' after parameter name", "Int")]
    public void ParameterListThatNeverCloses_LeavesTheMembersAfterIt(string member, string id, string message, string at)
    {
        var unit = ParseWithOneError($"class C {{\n{member}\nvar P: Int = 1\nfunc F() {{ }}\n}}", id, message, at);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            abandoned => Assert.Equal(new TextSpan("class C {\n".Length, member.Length), Assert.IsType<ErrorNode>(abandoned).Span),
            next => Assert.IsType<PropertyDeclaration>(next),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    [Fact]
    public void InfixAsANameAtTheStartOfALineInABrokenMember_StartsNoDeclaration()
        => ParseWithOneError("class A {\nfunc F(): Int = ) +\ninfix And b\n}", "SILK1002", "Unexpected ')'", ")", 26);

    [Theory]
    [InlineData("let ")]
    [InlineData("let class ")]
    [InlineData("let public ")]
    [InlineData("let public\n")]
    public void ManyKeywordsWithoutAName_TakeLinearTime(string keywords)
    {
        // Looking through all of them again at each one takes minutes.
        var source = string.Concat(Enumerable.Repeat(keywords, 40_000)) + "\nfunc F() { }";
        var time = System.Diagnostics.Stopwatch.StartNew();

        var unit = Parse(source);

        Assert.IsType<FunctionDeclaration>(unit.Declarations[^1]);
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Theory]
    [InlineData("public C(n: Int): ")]
    [InlineData("public C(n: Int) => ")]
    [InlineData("public F(n: Int): ")]
    [InlineData("init(n Int): ")]
    [InlineData("init(n Int ")]
    public void ManyModifiersBeforeTheInitOfABrokenConstructor_TakeLinearTime(string member)
    {
        // Looking through all of them again at each one takes minutes.
        var source = $"class C {{\n{member}{string.Concat(Enumerable.Repeat("private ", 40_000))}init() {{ }}\nfunc F() {{ }}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        var unit = Parse(source);

        var members = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Collection(members, first => Assert.IsType<ErrorNode>(first), second => Assert.IsType<FunctionDeclaration>(second));
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Fact]
    public void ManyInitsAfterManyWordsBeforeTheNameOfABrokenConstructor_TakeLinearTime()
    {
        // Looking for the name again at each 'init' takes a minute.
        var source = $"class C {{\npublic {string.Concat(Enumerable.Repeat("a ", 100_000))}C(x) "
            + $"{string.Concat(Enumerable.Repeat("init(1) ", 100_000))}\nfunc F() {{ }}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        var unit = Parse(source);

        var members = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Collection(members, first => Assert.IsType<ErrorNode>(first), second => Assert.IsType<FunctionDeclaration>(second));
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Fact]
    public void BodyOfALocalTypeAfterAStrayTokenAndAnotherKeyword_BelongsToTheType()
        => ParseWithOneError("func Main() {\nlet * class T\n{\nNope()\n)\n}\n}", "SILK1007", "Expected property name", "*");

    [Theory]
    [InlineData("func X(Int N)")]
    [InlineData("class X(Int N)")]
    public void ManyBracesAfterABrokenHeaderInABlock_TakeLinearTime(string header)
    {
        // Reading the statement from its start again at each '{' takes minutes.
        var source = $"func Main() {{\n{header}\n{string.Concat(Enumerable.Repeat("{ },\n", 40_000))}}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
        Assert.Single(parser.Diagnostics);
    }

    [Theory]
    [InlineData("class C(\nlet X: Int,\nprivate Int Y,\nlet Z: Int\n)", "SILK1012", "Expected ':' after parameter name", "Y")]
    [InlineData("class C(\nlet X: Int\nprivate Int Y,\nlet Z: Int\n)", "SILK1001", "Expected ')', got 'private'", "private")]
    [InlineData("class C {\ninit(\na: Int,\nprivate Int b,\nlet c: Int\n) { }\n}", "SILK1007", "Expected parameter name", "private")]
    [InlineData("class C {\ninit(\na: Int\nprivate Int b,\nlet c: Int\n) { }\n}", "SILK1001", "Expected ')', got 'private'", "private")]
    [InlineData("class C(\nlet X: Int\nprivate static Int Y,\nlet Z: Int\n)", "SILK1001", "Expected ')', got 'private'", "private")]
    [InlineData("class C {\ninit(\na: Int\nstatic private Int b,\nlet c: Int\n) { }\n}", "SILK1001", "Expected ')', got 'static'", "static")]
    public void ParameterWithAModifierAndItsTypeBeforeItsName_StartsNoDeclaration(string type, string id, string message, string at)
    {
        var unit = ParseWithOneError($"{type}\nfunc F() {{ }}", id, message, at);

        Assert.Equal(2, unit.Declarations.Length);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Theory]
    [InlineData("let\nfunc F() { }", "property", "func")]
    [InlineData("func private\nfunc F() { }", "function", "private")]
    [InlineData("func private\npublic func F() { }", "function", "private")]
    [InlineData("func F(\nfunc G() { }", "parameter", "func")]
    public void DeclarationOnTheLineAfterABrokenOne_IsKept(string members, string kind, string at)
    {
        var unit = ParseWithOneError(
            $"class C {{\n{members}\n}}", "SILK1007", $"Expected {kind} name",
            at, "class C {\n".Length + members.LastIndexOf(at, StringComparison.Ordinal));

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            abandoned => Assert.IsType<ErrorNode>(abandoned),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("init(s: String)", ": self.init(1) { }", "SILK1001", "Expected '(', got '.'", ".")]
    [InlineData("init(s: String)", ": self.init(x: Int) { }", "SILK1001", "Expected '(', got '.'", ".")]
    [InlineData("init(s: String)", "\n: self.init(1) { let x = 1 }", "SILK1001", "Expected '(', got '.'", ".")]
    [InlineData("init(s: String)", "=> self.init(1)", "SILK1001", "Expected '{', got '='", "=")]
    [InlineData("init(s: String)", "= self.init(1)", "SILK1001", "Expected '{', got '='", "=")]
    [InlineData("func X()", "self.init(1)", "SILK1014", "Expected member declaration", "self.init(1)")]
    [InlineData("func X()", "a.class B", "SILK1014", "Expected member declaration", "a.class B")]
    [InlineData("func X()", "a?.func B() { }", "SILK1014", "Expected member declaration", "a?.func B() { }")]
    [InlineData("func X()", "a.private(1)", "SILK1014", "Expected member declaration", "a.private(1)")]
    [InlineData("func X()", "a.extension B { }", "SILK1014", "Expected member declaration", "a.extension B { }")]
    [InlineData("func X()", "a.private let Z", "SILK1014", "Expected member declaration", "a.private let Z")]
    [InlineData("func X(a: Int = 1", "2, b: Int = self.init(1)) { }", "SILK1001", "Expected ')', got '2'", "2")]
    [InlineData("let X: A", ".class B { }", "SILK1014", "Expected member declaration", ".class B { }")]
    public void KeywordAfterADotInAMember_StartsNoMember(string member, string text, string id, string message, string at)
    {
        var abandoned = $"{member} {text}";

        var unit = ParseWithOneError(
            $"class C {{\n{abandoned}\nfunc G() {{ }}\n}}", id, message, at,
            "class C {\n".Length + abandoned.IndexOf(at, member.Length, StringComparison.Ordinal));

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.Equal(abandoned.Length, Assert.IsType<ErrorNode>(error).Span.Length),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("init(s: String)", ": init(1) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String)", ": init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String)", ": init(1): init(2) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String)", ": self.init(1): init(2) { }", "Expected '(', got '.'")]
    [InlineData("init(s: String)", ": private init(1) { }", "Expected 'self' or 'super', got 'private'")]
    [InlineData("init(s: String)", ": Foo, init(1) { }", "Expected 'self' or 'super', got 'Foo'")]
    [InlineData("init(s: String)", "=> init(1)", "Expected '{', got '='")]
    [InlineData("init(s: String)", "= init(1)", "Expected '{', got '='")]
    [InlineData("init(s: String)", "-> init(1) { }", "Expected '{', got '-'")]
    [InlineData("init(s: String)", "\n: init(1)\n{ }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(\ns: String\n)", ": init(1) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("private init(s: String)", ": init(1) { let x = 1 }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String", ": init(1) { }", "Expected ')', got ':'")]
    [InlineData("init(s: String", "5 init(1)) { }", "Expected ')', got '5'")]
    [InlineData("init", "s: String): init(1) { }", "Expected '(', got 's'")]
    [InlineData("init", ": init(1) { }", "Expected '(', got ':'")]
    [InlineData("init", "= init(1)", "Expected '(', got '='")]
    public void InitLaterOnTheLineOfABrokenConstructor_StartsNoMember(string constructor, string text, string message)
        => AssertOneBrokenMember($"{constructor} {text}", "SILK1001", message, message.Split('\'')[^2], constructor.Length);

    [Theory]
    [InlineData("func init(d: Double): init(1) { }")]
    [InlineData("private func init(d: Double) = init(1)")]
    [InlineData("func init<T>(d: T): private init(1) { }")]
    public void InitLaterOnTheLineOfAFunctionMeantAsAConstructor_StartsNoMember(string function)
        => AssertOneBrokenMember(function, "SILK1007", "Expected function name", "init", 0);

    private static void AssertOneBrokenMember(string member, string id, string message, string at, int searchFrom)
    {
        var unit = ParseWithOneError(
            $"class C {{\n{member}\nfunc G() {{ }}\n}}", id, message, at,
            "class C {\n".Length + member.IndexOf(at, searchFrom, StringComparison.Ordinal));

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.Equal(member.Length, Assert.IsType<ErrorNode>(error).Span.Length),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("init(s: String):", "\ninit(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String):", "\nprivate init(x: Int) { }", "Expected 'self' or 'super', got 'private'")]
    [InlineData("init(s: String): private", "\ninit(x: Int) { }", "Expected 'self' or 'super', got 'private'")]
    [InlineData("init(s: String)", "\ninit(x: Int) { }", "Expected '{', got 'init'")]
    [InlineData("init(s: String)", "\nprivate init(x: Int) { }", "Expected '{', got 'private'")]
    [InlineData("init(s: String): init(1);", " init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String): init(1);", " private init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    public void InitThatIsNotLaterOnTheLineOfABrokenConstructor_IsStillAConstructor(string broken, string constructor, string message)
    {
        var members = broken + constructor;
        var (id, at) = message.Split('\'') is [.., var got, ""] ? ("SILK1001", got) : ("SILK1007", "init");
        var unit = ParseWithOneError(
            $"class C {{\n{members}\n}}", id, message, at,
            "class C {\n".Length + members.IndexOf(at, members.IndexOf(')', 0, broken.Length) + 1, StringComparison.Ordinal));

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.Equal(broken.Length, Assert.IsType<ErrorNode>(error).Span.Length),
            next => Assert.Equal(constructor.Trim().Length, Assert.IsType<ConstructorDeclaration>(next).Span.Length));
    }

    [Theory]
    [InlineData("class C", "public C(n: Int) init(x: Int) { }", 0)]
    [InlineData("struct C", "public C(n: Int) init(x: Int) { }", 0)]
    [InlineData("class C", "class B { }\npublic C(n: Int) init(x: Int) { }", 0)]
    [InlineData("class C", "public B(n: Int): private\ninit(x: Int) { }", 1)]
    public void InitOnTheLineOfABrokenFunction_BelongsToItWhenItIsNamedLikeItsType(string type, string members, int constructors)
    {
        var unit = Parse($"{type} {{\n{members}\n}}");

        var body = Assert.IsAssignableFrom<TypeDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Equal(constructors, body.OfType<ConstructorDeclaration>().Count());
        Assert.Single(body.OfType<ErrorNode>());
    }

    [Theory]
    [InlineData("import A.", "class B { }")]
    [InlineData("namespace A.", "class B { }")]
    [InlineData("import A.", "private let X")]
    [InlineData("namespace A.", "internal open func F( { }")]
    public void KeywordAfterADotInADirective_StartsNoDeclaration(string directive, string text)
    {
        var unit = ParseWithOneError($"{directive}{text}\nfunc G() {{ }}", "SILK1011", "Expected identifier after '.'", text.Split(' ')[0]);

        Assert.Collection(unit.Declarations,
            error => Assert.IsType<ErrorNode>(error),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("self.init(1)")]
    [InlineData("self.init(x: Int) { }")]
    [InlineData("a.class B")]
    public void KeywordAfterADotOnALineOfItsOwn_StartsNoDeclaration(string text)
    {
        var topLevel = ParseWithOneError($"{text}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{text.Split('.')[0]}'", text);
        var member = ParseWithOneError($"class C {{\n{text}\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", text);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
        {
            Assert.Collection(nodes,
                error => Assert.IsType<ErrorNode>(error),
                next => Assert.IsType<FunctionDeclaration>(next));
        }
    }

    [Theory]
    [InlineData("private (var X: Int = 0)")]
    [InlineData("private (private var X: Int = 0)")]
    [InlineData("private [func X() {\n}]")]
    [InlineData("private .init(1)")]
    [InlineData("private .let { it }")]
    public void KeywordAfterModifiersInBracketsThatCloseOrUsedAsAMember_StartsNoDeclaration(string text)
    {
        var at = "private ".Length;
        var unit = ParseWithOneError(
            $"class C {{\n{text}\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", text.Substring(at, 1), "class C {\n".Length + at);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.Equal(text.Length, Assert.IsType<ErrorNode>(error).Span.Length),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("(var X: Int = 0)")]
    [InlineData("[private var X: Int = 0]")]
    [InlineData("(let X: Int,\nlet Y: Int) { }")]
    [InlineData("(func X() {\n})")]
    [InlineData(".init(1)")]
    [InlineData(". private init(a: Int) { }")]
    [InlineData(".let { it }")]
    public void KeywordInBracketsThatCloseOrUsedAsAMember_StartsNoDeclaration(string text)
    {
        var unit = ParseWithOneError($"class C {{\n{text}\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", text);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.IsType<ErrorNode>(error),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("= object { let y = 1 }", "=", "Unexpected '='")]
    [InlineData("?.let { it }", "?.", "Unexpected '?.'")]
    [InlineData("if a\n&& ! let y = b {\n}", "&", "Expected '{', got '&'")]
    public void KeywordThatStartsNoLocalAfterAStrayToken_IsSkipped(string text, string at, string message)
    {
        var source = $"func Main() {{\n{text}\n}}";

        var unit = ParseWithOneError(source, message[0] == 'U' ? "SILK1002" : "SILK1001", message, at);

        AssertAbandoned(Assert.Single(BodyOf(Assert.Single(unit.Declarations)).Statements), source, text);
    }

    [Theory]
    [InlineData(") ")]
    [InlineData(") let x = 1; ")]
    [InlineData(") let x = 1 ")]
    [InlineData("?. let ")]
    [InlineData(") private ")]
    public void ManyStrayTokensInABlock_TakeLinearTime(string text)
    {
        var source = $"func Main() {{\n{string.Concat(Enumerable.Repeat(text, 100_000))}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        Parse(source);

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Theory]
    [InlineData(".init")]
    [InlineData(".class.name")]
    [InlineData(".let")]
    [InlineData(".let<Int>({ it })")]
    [InlineData(".init + 1")]
    [InlineData(".init to 5")]
    [InlineData(".subscript And b")]
    [InlineData(".var = 5")]
    public void KeywordAsAMemberNameOnTheLineAfterBrokenText_StartsNoDeclaration(string line)
    {
        foreach (var broken in new[] { "func F(): Int = foo(1 2)", "func F(): Int = foo(1 2) { 1 }" })
        {
            var unit = ParseWithOneError($"class C {{\n{broken}\n{line}\nfunc G() {{ }}\n}}", "SILK1001", "Expected ')', got '2'", "2");

            Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
                error => Assert.IsType<ErrorNode>(error),
                next => Assert.IsType<FunctionDeclaration>(next));
        }
    }

    [Theory]
    [InlineData("class T", "[", "let A: Int, let B: Int) { }")]
    [InlineData("class T", "[", "var A: Int) {\nfunc F(): Int = A\n}")]
    [InlineData("class T $\n", "", "( let A: Int\n, let B: Int\n) { }")]
    [InlineData("class T $\n", "", "( let A: Int,\nlet B: Int\n) { }")]
    [InlineData("class T $\n", "", "(\nlet A: Int\nlet B: Int\n) { }")]
    public void ParametersAfterABrokenHeader_StartNoDeclaration(string header, string at, string rest)
    {
        foreach (var (before, after) in new[] { ("", ""), ("class C {\n", "\n}") })
        {
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(
                SourceText.From($"{before}{header}{at}{rest}\nfunc G() {{ }}{after}")));

            var unit = parser.Parse();

            // The lexer reports the '$' itself.
            Assert.Equal(before.Length + header.Length - (at.Length == 0 ? 2 : 0), Assert.Single(parser.Diagnostics).Span.Start);
            var nodes = before.Length == 0 ? unit.Declarations : Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
            Assert.IsType<FunctionDeclaration>(nodes[^1]);
            Assert.All(nodes.SkipLast(1), static node => Assert.IsType<ErrorNode>(node));
        }
    }

    /// <summary>
    /// A bracket alone on its line may start a list of parameters without a <c>,</c>, so any closer closes it.
    /// </summary>
    [Fact]
    public void StrayOpenBracketOnALineOfItsOwn_IsClosedInALaterMember()
    {
        var unit = ParseWithOneError(
            "class C {\n(\nvar X: Int = 0\nfunc F() { }\nfunc G() { } )\nfunc H() { }\n}", "SILK1014", "Expected member declaration",
            "(\nvar X: Int = 0\nfunc F() { }\nfunc G() { } )");

        Assert.Equal(
            [typeof(ErrorNode), typeof(FunctionDeclaration)],
            Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members.Select(static member => member.GetType()));
    }

    [Theory]
    [InlineData("( var X: Int = 0\n")]
    [InlineData(". var X: Int = 0\n")]
    [InlineData("( var X: Int = 0; ")]
    [InlineData("( let X: Int ; ; ")]
    [InlineData("( func F() { } ")]
    [InlineData("( var X: Int = f(; ")]
    [InlineData(". var X: Int = f(; ")]
    [InlineData("( init(; ")]
    [InlineData(". func F(\n")]
    [InlineData(". func F(a: Int { }\n")]
    [InlineData("( . ")]
    [InlineData("( .let { } ")]
    [InlineData("private ( var X: Int = 0\n")]
    [InlineData("private ( var X: Int = 0 ")]
    [InlineData("private . var X: Int = 0\n")]
    [InlineData("private ( var X: Int = 0\nfunc F() { }\n")]
    [InlineData("private ( ")]
    [InlineData("private . ")]
    [InlineData("private .\n")]
    [InlineData("private ( [ private .\n")]
    public void ManyStrayOpenBracketsOrDots_TakeLinearTime(string text)
    {
        // Looking for the end of the brackets up to the end of the body from each one takes minutes.
        AssertTakesLinearTime(text);
    }

    [Theory]
    [InlineData("let A: class Int = 1\n")]
    [InlineData("let A: class Int = 1 as class Int ")]
    public void ManyTypeKeywordsBeforeTypes_TakeLinearTime(string text) => AssertTakesLinearTime(text);

    private static void AssertTakesLinearTime(string text)
    {
        var source = $"class C {{\n{string.Concat(Enumerable.Repeat(text, 100_000))}\nfunc F() {{ }}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        Parse(source);

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Theory]
    [InlineData("func X() a.", "a.")]
    [InlineData("func X() a?.", "a?.")]
    public void DeclarationOnTheLineAfterADot_IsKept(string incomplete, string text)
    {
        var unit = ParseWithOneError(
            $"class C {{\n{incomplete}\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", text);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.IsType<ErrorNode>(error),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    // The keyword on the line after the '.' starts a declaration, statement or accessor, whatever the unfinished
    // line would name with it.
    [Theory]
    [InlineData("let X: Int = s.", "SILK1007", "Expected member name")]
    [InlineData("let X: Int = s?.", "SILK1007", "Expected member name")]
    [InlineData("var X = 1 + s. // comment", "SILK1007", "Expected member name")]
    [InlineData("func X(): Int = s.", "SILK1007", "Expected member name")]
    [InlineData("var X: Int get() = s.", "SILK1007", "Expected member name")]
    [InlineData("func X(a: Int = s.", "SILK1007", "Expected member name")]
    [InlineData("let X = s as A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("let X = \\A.", "SILK1009", "Expected member name after '.' in key path")]
    [InlineData("let X: A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("let X: A.B. // comment", "SILK1011", "Expected identifier after '.'")]
    [InlineData("let X: List<A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("let X: (Int) -> A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("func X(): A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("class X : A.", "SILK1011", "Expected identifier after '.'")]
    public void DeclarationAfterALineThatEndsInADot_IsWhole(string unfinished, string id, string message)
    {
        foreach (var next in new[] { "func G() { }", "private func G() { }", "class G { }", "infix func G(a: Int) { }", "extension G { }" })
        {
            var topLevel = ParseWithOneError($"{unfinished}\n{next}", id, message, next.Split(' ')[0], unfinished.Length + 1);
            AssertNextIsWhole(topLevel.Declarations);

            var member = ParseWithOneError($"class C {{\n{unfinished}\n{next}\n}}", id, message, next.Split(' ')[0], unfinished.Length + 11);
            AssertNextIsWhole(Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members);

            void AssertNextIsWhole(ImmutableArray<SyntaxNode> nodes) => Assert.Collection(nodes,
                error => Assert.Equal("X", Assert.IsType<ErrorNode>(error).Declaration?.Name?.Value),
                whole => Assert.Equal(next.Length, whole.Span.Length));
        }
    }

    [Theory]
    [InlineData("let x = s.", "SILK1007", "Expected member name")]
    [InlineData("s?.", "SILK1007", "Expected member name")]
    [InlineData("return s.", "SILK1007", "Expected member name")]
    [InlineData("if s.", "SILK1007", "Expected member name")]
    [InlineData("let x = s is A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("let x = \\A.", "SILK1009", "Expected member name after '.' in key path")]
    [InlineData("let x: A.", "SILK1011", "Expected identifier after '.'")]
    [InlineData("let x: List<A.", "SILK1011", "Expected identifier after '.'")]
    public void StatementAfterALineThatEndsInADot_IsWhole(string unfinished, string id, string message)
    {
        string[] nexts =
        [
            "let y = 1", "if a { }", "while a { }", "return 1", "self.F()", "func G() { }", "true", "extension G { }",
            "(a as A).G()", "((a) + 1).G()", "(a).G()", "(a - (b)).G()",
        ];
        foreach (var next in nexts)
        {
            var at = next[0] == '(' ? "(" : next.Split(' ', '.')[0];
            var unit = ParseWithOneError($"func F() {{\n{unfinished}\n{next}\n}}", id, message, at, unfinished.Length + 12);

            Assert.Collection(BodyOf(Assert.Single(unit.Declarations)).Statements,
                error => Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(error).Expression),
                whole => Assert.Equal(next.Length, whole.Span.Length));
        }
    }

    [Fact]
    public void ParenthesisAfterATypeThatEndsInAQuestionDot_StartsAStatement()
    {
        var unit = ParseWithOneError(
            "func F() {\nlet x: A?.\n(s).G()\n}", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", "?.");

        Assert.Collection(BodyOf(Assert.Single(unit.Declarations)).Statements,
            error => Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(error).Expression),
            next => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(next).Expression));
    }

    [Theory]
    [InlineData("s.", "SILK1007", "Expected member name")]
    [InlineData("s as A.", "SILK1011", "Expected identifier after '.'")]
    public void WhenEntryAfterALineThatEndsInADot_AbandonsTheStatement(string value, string id, string message)
    {
        var source = $"func F() {{\nwhen x {{\n1 -> {value}\nelse -> 2\n}}\nlet y = 1\n}}";

        var unit = ParseWithOneError(source, id, message, "else");

        Assert.Collection(BodyOf(Assert.Single(unit.Declarations)).Statements,
            error => Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(error).Expression),
            next => Assert.IsType<LocalDeclarationStatement>(next));
    }

    [Theory]
    [InlineData("let x: A.\n", "")]
    [InlineData("let x: A.", "")]
    [InlineData("func F() {\nlet x: A.\n}", "}")]
    [InlineData("class C : A.\n{ let x: Int }", "{")]
    public void TypeThatEndsInADot_LacksAnIdentifier(string source, string at)
        => ParseWithOneError(source, "SILK1011", "Expected identifier after '.'", at, at.Length == 0 ? null : source.LastIndexOf(at[0]));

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
        Assert.Null(Assert.IsType<SelfExpression>(expr).Label);
    }

    [Fact]
    public void Parse_LabeledSelfExpression()
    {
        var access = Assert.IsType<MemberAccessExpression>(ParseExpression("self@Outer.name"));

        var self = Assert.IsType<SelfExpression>(access.Target);
        Assert.Equal("Outer", self.Label?.Value);
        Assert.Equal("self@Outer".Length, self.Span.Length);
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

    [Theory]
    [InlineData("super.F()", null, null)]
    [InlineData("super<Base>.F()", "Base", null)]
    [InlineData("super@Outer.F()", null, "Outer")]
    [InlineData("super<Base>@Outer.F()", "Base", "Outer")]
    [InlineData("super<N.Base>.F()", "N.Base", null)]
    [InlineData("super<List<Pair<Int, List<Int>>>>@Outer.F()", "List<Pair<Int, List<Int>>>", "Outer")]
    [InlineData("super <Base> .F()", "Base", null)]
    public void Parse_SuperWithABaseTypeAndALabel(string source, string? baseType, string? label)
    {
        var call = Assert.IsType<CallExpression>(ParseExpression(source));
        var access = Assert.IsType<MemberAccessExpression>(call.Callee);
        var super = Assert.IsType<SuperExpression>(access.Target);

        Assert.Equal(baseType, super.BaseType is { Span: var span } ? source.Substring(span.Start, span.Length) : null);
        Assert.Equal(label, super.Label?.Value);
        Assert.Equal(source[..source.LastIndexOf('.')].TrimEnd().Length, super.Span.Length);
        Assert.Equal(baseType is null ? 0 : 1, super.Children.Count());
    }

    /// <summary>
    /// The binder reports that a member must follow <c>super</c>.
    /// </summary>
    [Fact]
    public void Parse_SuperBeforeALessThanThatStartsNoType_IsAnOperand()
    {
        var comparison = Assert.IsType<BinaryExpression>(ParseExpression("super < 3"));
        Assert.IsType<SuperExpression>(comparison.Left);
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
