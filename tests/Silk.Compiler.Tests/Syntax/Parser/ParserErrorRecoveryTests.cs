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
    public void MissingCloseParen_AbandonsTheStatement_AndNoTokenIsReused()
    {
        // The argument list runs across lines, so 'H' is where the ')' belongs.
        const string source = "func Main() {\n    G(1\n    H()\n}\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected ')', got 'H'", "H");

        var block = BodyOf(Assert.Single(unit.Declarations));
        AssertAbandoned(Assert.Single(block.Statements), source, "G(1\n    H()");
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
    /// the statement after it is parsed (rules 6.21.1, 6.21.2 and 6.23.1).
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
    [InlineData("F() catch { F() }", 5, "SILK1002", "Unexpected 'catch'")]
    [InlineData("if c { F() } finally { F() }", 14, "SILK1002", "Unexpected 'finally'")]
    [InlineData("when c { true -> F() catch { F() } }", 22, "SILK1002", "Unexpected 'catch'")]
    [InlineData("try { } finally { } catch { }", 21, "SILK1025", "'catch' must come before 'finally'")]
    [InlineData("try { } catch { } finally { }  catch e: X { F() } finally { }", 32, "SILK1025", "'catch' must come before 'finally'")]
    [InlineData("let x = try { 1 } finally { } catch { 2 }", 31, "SILK1025", "'catch' must come before 'finally'")]
    [InlineData("try { } finally { } finally { }", 21, "SILK1026", "A 'try' can have only one 'finally' block")]
    [InlineData("try { } catch { throw }", 17, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw; F()", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw )", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("if a ?? throw { }", 9, "SILK1027", "'throw' needs an exception")]
    [InlineData("F(throw, 1)", 3, "SILK1027", "'throw' needs an exception")]
    [InlineData("let x = c ? throw : 1", 13, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw\nx = 5", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw\nx.Y += 5", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw\nwhile c { F() }", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw\na@ while c { F() }", 1, "SILK1027", "'throw' needs an exception")]
    [InlineData("throw while c { F() }", 7, "SILK1002", "Unexpected 'while'")]
    [InlineData("let y = a ?? throw\nx = 5", 14, "SILK1027", "'throw' needs an exception")]
    [InlineData("F(throw\nx = 5)", 3, "SILK1027", "'throw' needs an exception")]
    [InlineData("when c { true -> throw\nx = 5 }", 18, "SILK1027", "'throw' needs an exception")]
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

    /// <summary>
    /// An assignment on the line after a <c>throw</c> is a statement of its own.
    /// </summary>
    [Fact]
    public void AssignmentAfterAThrowWithoutOperand_IsTheNextStatement()
    {
        var unit = ParseWithOneError("func Main() {\nthrow\nx = 5\n}\n", "SILK1027", "'throw' needs an exception", "throw");

        Assert.Collection(BodyOf(Assert.Single(unit.Declarations)).Statements,
            static first => Assert.IsType<ThrowExpression>(Assert.IsType<ExpressionStatement>(first).Expression),
            static second => Assert.IsType<AssignmentStatement>(second));
    }

    /// <summary>
    /// An error in the assignment after a <c>throw</c> is reported once.
    /// </summary>
    [Theory]
    [InlineData("a[throw] = 5", "3:3 'throw' needs an exception")]
    [InlineData("a[try { let q = ; 1 } catch { 2 }] = 5", "3:17 Unexpected ';'")]
    [InlineData("x = = 5", "3:5 Unexpected '='")]
    public void ErrorInAnAssignmentAfterAThrow_IsReportedOnce(string assignment, string expected)
    {
        var text = SourceText.From($"func Main() {{\nthrow\n{assignment}\n}}\n");
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        parser.Parse();

        Assert.Equal(["2:1 'throw' needs an exception", expected], parser.Diagnostics.Select(error =>
        {
            var (line, column) = text.GetLineAndColumn(error.Span.Start);
            return $"{line}:{column} {error.Message}";
        }));
    }

    /// <summary>
    /// The conditions of an entry on the line after a <c>throw</c> are no operand of it, so the entry is kept.
    /// </summary>
    [Theory]
    [InlineData("throw", "2")]
    [InlineData("throw", "-2")]
    [InlineData("throw", "(2)")]
    [InlineData("throw", "2, 3")]
    [InlineData("throw", "2,\n3")]
    [InlineData("throw", "2\n")]
    [InlineData("throw", "\"a\"")]
    [InlineData("throw", "\"a${b}\"")]
    [InlineData("throw", ".Friday")]
    [InlineData("throw", "x")]
    [InlineData("throw", "n == 2")]
    [InlineData("throw", "(n == 2) && x")]
    [InlineData("throw", "!x")]
    [InlineData("throw", "x is Int")]
    [InlineData("throw", "is Int")]
    [InlineData("throw", "!is Int")]
    [InlineData("throw", "in 2...3")]
    [InlineData("throw", "!in 2...3")]
    [InlineData("throw", "when x {\ntrue -> 1\nelse -> 2\n}")]
    [InlineData("s ?? throw", "2")]
    [InlineData("return throw", "2")]
    [InlineData("throw\nthrow", "2")]
    public void EntryAfterAThrowWithoutOperand_IsTheNextEntry(string body, string conditions)
    {
        var source = $"func Main() {{\nwhen n {{\n1 -> {body}\n{conditions} -> F()\nelse -> G()\n}}\n}}\n";
        var unit = ParseWithOneError(source, "SILK1027", "'throw' needs an exception", "throw", source.LastIndexOf("throw", StringComparison.Ordinal));

        var entries = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(BodyOf(Assert.Single(unit.Declarations)).Statements)).Expression).Entries;
        Assert.Equal(3, entries.Length);
        Assert.Equal(conditions.TrimEnd(), source[entries[1].Conditions[0].Span.Start..entries[1].Conditions[^1].Span.End]);
    }

    /// <summary>
    /// An error in the entry after a <c>throw</c> is reported once, and so is each <c>throw</c> without an exception.
    /// </summary>
    [Theory]
    [InlineData("2 -> throw\n3 -> F()", "4:6 'throw' needs an exception")]
    [InlineData("F(throw) -> F()", "4:3 'throw' needs an exception")]
    [InlineData("F(try { let q = ; 1 } catch { 2 }) -> F()", "4:17 Unexpected ';'")]
    [InlineData("when x {\n1 -> throw\n2 -> 3\n} -> F()", "5:6 'throw' needs an exception")]
    public void ErrorInAnEntryAfterAThrow_IsReportedOnce(string entry, string expected)
    {
        var text = SourceText.From($"func Main() {{\nwhen n {{\n1 -> throw\n{entry}\n}}\n}}\n");
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        parser.Parse();

        Assert.Equal(["3:6 'throw' needs an exception", expected], parser.Diagnostics.Select(error =>
        {
            var (line, column) = text.GetLineAndColumn(error.Span.Start);
            return $"{line}:{column} {error.Message}";
        }));
    }

    /// <summary>
    /// What follows each <c>throw</c> is parsed again as what it is, but not once more for each <c>throw</c> around it, which would take
    /// more than a million times as long here.
    /// </summary>
    [Theory]
    [InlineData("when n {\n1 -> throw\n", "2", " -> 3\n}")]
    [InlineData("throw\na[if c {\n", "1", "\n} else {\n2\n}] = 5")]
    public void ThrowsWithoutOperandInEachOther_AreEachReportedOnce(string before, string innermost, string after)
    {
        const int depth = 30;
        var nested = string.Concat(Enumerable.Repeat(before, depth)) + innermost + string.Concat(Enumerable.Repeat(after, depth));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"func Main() {{\n{nested}\n}}\n")));

        parser.Parse();

        Assert.Equal(depth, parser.Diagnostics.Count(static error => error.Message == "'throw' needs an exception"));
        Assert.Equal(depth, parser.Diagnostics.Count());
    }

    /// <summary>
    /// An operand on the next line of an entry has no <c>-></c> after it, though it may hold one.
    /// </summary>
    [Theory]
    [InlineData("Exception(\"a\")")]
    [InlineData("x is () -> Int ? A() : B()")]
    [InlineData("if x {\nA()\n} else {\nB()\n}")]
    [InlineData("when x {\ntrue -> A()\nelse -> B()\n}")]
    public void OperandOnTheNextLineOfAnEntry_IsParsed(string operand)
    {
        var source = $"func Main() {{\nwhen n {{\n1 -> throw\n{operand}\n2 -> F()\nelse -> G()\n}}\n}}\n";
        var entries = Assert.IsType<WhenExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(BodyOf(Assert.Single(Parse(source).Declarations)).Statements)).Expression).Entries;

        Assert.Equal(3, entries.Length);
        var thrown = Assert.IsType<ThrowExpression>(entries[0].Body).Expression;
        Assert.Equal(operand, source[thrown.Span.Start..thrown.Span.End]);
    }

    /// <summary>
    /// A name with another expression after it on its line belongs to the same mistake, so the statement that ends in it is abandoned with it.
    /// Any other statement is kept.
    /// </summary>
    [Theory]
    [InlineData("throw a F()", "F()", true)]
    [InlineData("return a F()", "F()", true)]
    [InlineData("x = a F()", "F()", true)]
    [InlineData("x += s ?? a F()", "F()", true)]
    [InlineData("x = c ? 1 : -a 5", "5", true)]
    [InlineData("a { F() }", "{ F() }", true)]
    [InlineData("throw a() F()", "F()", false)]
    [InlineData("x = a.B F()", "F()", false)]
    [InlineData("x = 1 F()", "F()", false)]
    public void ExpressionAfterAName_AbandonsTheStatementBeforeIt(string statement, string text, bool isAbandoned)
    {
        var source = $"func Main() {{\n{statement}\n}}\n";
        var unit = ParseWithOneError(source, "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", text);

        var statements = BodyOf(Assert.Single(unit.Declarations)).Statements;
        AssertAbandoned(statements[^1], source, isAbandoned ? statement : text);
        Assert.Equal(isAbandoned ? 1 : 2, statements.Length);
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

    // It is not among the lines that continue an expression (rule 6.27).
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
    // The nullable '?' touches its type (rule 5.9.7), and no ternary can start after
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

    [Theory]
    [InlineData("ref")]
    [InlineData("vararg")]
    public void ParameterModifierBeforeALocal_StartsNoDeclaration(string modifier)
    {
        var source = $"func Main() {{\n    {modifier} let x = 1\n}}\n";

        var unit = ParseWithOneError(source, "SILK1002", $"Unexpected '{modifier}'", modifier);

        AssertAbandoned(Assert.Single(BodyOf(Assert.Single(unit.Declarations)).Statements), source, $"{modifier} let x = 1");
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
    [InlineData("{")]
    [InlineData("{ 1")]
    [InlineData("{ 1;")]
    [InlineData("{ return")]
    [InlineData("{ x -> x")]
    [InlineData("{ { 1")]
    [InlineData("if true { 1")]
    [InlineData("if true { if true { 1")]
    [InlineData("when (1) {")]
    [InlineData("when (1) { 1 -> 2")]
    [InlineData("when (1) { 1 -> { 2")]
    [InlineData("object {")]
    [InlineData("object { func f() { 1")]
    [InlineData("object { var x: Int get() {")]
    [InlineData("object { var x: Int get() = 1 set(v) { v")]
    [InlineData("object { class D {")]
    [InlineData("object { struct D {")]
    [InlineData("object { interface I {")]
    [InlineData("object { class D { func f() { 1")]
    [InlineData("object { enum E {")]
    [InlineData("object { enum E { A,")]
    public void BodyCutOffInsideAnInterpolation_EndsWithItsString(string interpolation)
    {
        var statement = $"let s = \"${{ {interpolation}";
        var source = $"func Main() {{\n    {statement}\n    G()\n}}\nfunc F() {{ }}\n";

        var unit = ParseWithOneCutOffString(source, statement);

        Assert.Equal(2, unit.Declarations.Length);
        var block = BodyOf(unit.Declarations[0]);
        Assert.Equal(2, block.Statements.Length);
        AssertAbandoned(block.Statements[0], source, statement);
        Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    [Fact]
    public void BodyCutOffInsideAnInterpolation_InAnArgument_LeavesTheBraceToTheBlock()
    {
        // The '(' is still open after the string, so the statement runs on as it does for
        // any missing ')', but it reports nothing more and ends with its block.
        const string source = "func Main() {\n    G(\"${ { 1\n    G()\n}\nfunc F() { }\n";

        var unit = ParseWithOneCutOffString(source, "G(\"${ { 1");

        Assert.Equal(2, unit.Declarations.Length);
        AssertAbandoned(Assert.Single(BodyOf(unit.Declarations[0]).Statements), source, "G(\"${ { 1\n    G()");
    }

    [Theory]
    [InlineData("let s = \"${ { 1")]
    [InlineData("func f() = \"${ when (1) { 1 -> 2")]
    public void BodyCutOffInsideAnInterpolation_InAMember_LeavesTheNextMember(string member)
    {
        var source = $"class C {{\n    {member}\n    func g() {{ }}\n}}\nfunc F() {{ }}\n";

        var unit = ParseWithOneCutOffString(source, member);

        Assert.Equal(2, unit.Declarations.Length);
        var members = Assert.IsType<ClassDeclaration>(unit.Declarations[0]).Members;
        Assert.Equal(2, members.Length);
        Assert.IsType<ErrorNode>(members[0]);
        Assert.IsType<FunctionDeclaration>(members[1]);
    }

    [Fact]
    public void NestedStringsCutOffWithABodyOpen_AreReportedOnceAndNothingElse()
    {
        const string source = "func Main() {\n    let s = \"${ { \"${ { 1\n    G()\n}\nfunc F() { }\n";

        var unit = ParseWithOneCutOffString(source, "let s = \"${ { \"${ { 1");

        Assert.Equal(2, BodyOf(unit.Declarations[0]).Statements.Length);
    }

    [Theory]
    [InlineData("x, y", ",")]
    [InlineData("x: Int", ":")]
    public void LambdaCutOffInsideAnInterpolation_TakesNoArrowFromALaterLine(string body, string at)
    {
        var source = $"func Main() {{\n    let s = \"${{ {{ {body}\n    let f = {{ z -> z }}\n}}\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Collection(
            parser.Diagnostics,
            d => Assert.Equal("Unterminated string literal", d.Message),
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Parser.MissingSeparator, d.Descriptor);
                Assert.Equal(source.IndexOf(at, StringComparison.Ordinal), d.Span.Start);
            });
        Assert.Equal(2, BodyOf(Assert.Single(unit.Declarations)).Statements.Length);
    }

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

    [Theory]
    [InlineData("123 public func f() {}\n", "SILK1002", "Unexpected '123'")]
    [InlineData("class C { 123 public func f() {} }", "SILK1014", "Expected member declaration")]
    public void RunBeforeADeclarationWithAModifier_StopsAtTheModifier(string source, string id, string message)
    {
        var unit = ParseWithOneError(source, id, message, "123");

        var declarations = unit.Declarations[0] is ClassDeclaration type ? type.Members : unit.Declarations;
        Assert.Equal(2, declarations.Length);
        var function = Assert.IsType<FunctionDeclaration>(declarations[1]);
        Assert.Equal(TokenKind.PublicKeyword, Assert.Single(function.Modifiers).Token.Kind);
    }

    [Theory]
    [InlineData("ref func f() {}\n", "SILK1002", "Unexpected 'ref'", "ref")]
    [InlineData("vararg func f() {}\n", "SILK1002", "Unexpected 'vararg'", "vararg")]
    [InlineData("class C { vararg func f() {} }", "SILK1014", "Expected member declaration", "vararg")]
    public void ParameterModifier_StartsNoDeclaration(string source, string id, string message, string at)
    {
        var unit = ParseWithOneError(source, id, message, at);

        var declarations = unit.Declarations[0] is ClassDeclaration type ? type.Members : unit.Declarations;
        Assert.Equal(2, declarations.Length);
        Assert.Empty(Assert.IsType<FunctionDeclaration>(declarations[1]).Modifiers);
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
    [InlineData("class A(let X: Int)", "extends B { func F() { } }")]
    [InlineData("class A(\nlet X: Int\n)", "extends B\n{ func F() { } }")]
    [InlineData("public struct A", "123")]
    [InlineData("class A(let X: Int)", "extends B(1, [2")]
    public void UnexpectedTextAfterATypeHeader_IsOneErrorNodeWithTheHeader(string header, string text)
    {
        var declaration = $"{header} {text}";

        var topLevel = ParseWithOneError($"{declaration}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{text.Split(' ')[0]}'", text);
        var nested = ParseWithOneError($"class Outer {{\n{declaration}\nfunc G() {{ }} }}", "SILK1014", "Expected member declaration", text);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(nested.Declarations)).Members })
        {
            Assert.Equal(2, nodes.Length);
            var error = Assert.IsType<ErrorNode>(nodes[0]);
            Assert.Equal(declaration.Length, error.Span.Length);
            Assert.Equal("A", error.Declaration?.Name?.Value);
            Assert.IsType<FunctionDeclaration>(nodes[1]);
        }
    }

    /// <summary>
    /// The parameters of a header without its <c>(</c>, and the body after them, belong to the type.
    /// </summary>
    [Theory]
    [InlineData("class A let N: Int) { }", "let")]
    [InlineData("struct A let X: Int, let Y: Int) { }", "let")]
    [InlineData("class A var N: Int) : B(1) { let P: Int = 1 }", "var")]
    [InlineData("class A let N: Int)\n{\n    func F() { }\n}", "let")]
    [InlineData("class A let N: Int,\n    private let M: Int\n) { }", "let")]
    [InlineData("class A private let N: Int, vararg let M: Int) { }", "private")]
    [InlineData("class A private N: Int) { }", "private")]
    [InlineData("class A<T> let N: List<T>) { }", "let")]
    [InlineData("class A(let M: Int) let N: Int) { }", "let", 20)]
    [InlineData("class A let N: Int = F(1, [2]), let M: Int = 3) { }", "let")]
    [InlineData("class A let N: (Int) -> Int = { it }, let M: Int) { }", "let")]
    [InlineData("class A let N: Int, let M: Int { func F() { } }", "let")]
    [InlineData("class A N: Int, let M: Int) { }", "N")]
    [InlineData("class A(let M: Int) extends B(1), private C { }", "extends")]
    [InlineData("interface A let N: Int) { }", "let")]
    [InlineData("object A let N: Int, let M: Int) { }", "let")]
    [InlineData("class A let) { }", "let")]
    [InlineData("class A let object: Int, let init: Int) { }", "let")]
    [InlineData("class A let N: Int = 1 +\n    2, let M: Int) { }", "let")]
    [InlineData("class A let N: Int = a.\n    F(1), let M: Int) { }", "let")]
    [InlineData("class A let N: Map<\n    Int,\n    Int\n>, let M: Int) { }", "let")]
    [InlineData("class A let N: Any = object { }, let M: Int { let P: Int = 1 }", "let")]
    [InlineData("class A let N: Map<String, Int>, let M: Int) { }", "let")]
    [InlineData("class A let N: Bool = a < b, let M: Int { }", "let")]
    [InlineData("class A let N: Int = Config.get(1), let M: Int) { }", "let")]
    [InlineData("class A private Int N, private Int M) { }", "private")]
    [InlineData("class A let N: Int = if a { 1 } else { 2 }, let M: Int) { }", "let")]
    [InlineData("class A let N: Int, private let M: Int", "let")]
    public void ParametersAfterATypeHeader_AreOneErrorNodeWithTheHeaderAndTheBody(string declaration, string at, int? atOffset = null)
    {
        var offset = atOffset ?? declaration.IndexOf(at, StringComparison.Ordinal);
        const string Outer = "class Outer {\n";

        var topLevel = ParseWithOneError($"{declaration}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{at}'", at, offset);
        var nested = ParseWithOneError(
            $"{Outer}{declaration}\nfunc G() {{ }} }}", "SILK1002", $"Unexpected '{at}'", at, Outer.Length + offset);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(nested.Declarations)).Members })
        {
            Assert.Equal(2, nodes.Length);
            var error = Assert.IsType<ErrorNode>(nodes[0]);
            Assert.Equal(declaration.Length, error.Span.Length);
            Assert.Equal("A", error.Declaration?.Name?.Value);
            Assert.IsType<FunctionDeclaration>(nodes[1]);
        }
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

    /// <summary>
    /// A declaration on the line of a type's header is broken too, but is no part of the type.
    /// </summary>
    [Theory]
    [InlineData("class A", "let N: Int = 1", "let")]
    [InlineData("class A(let M: Int)", "private var N: Int", "private")]
    [InlineData("struct A", "class N(let X: Int) { }", "class")]
    [InlineData("class A", "public func N(a: Int) { }", "public")]
    [InlineData("interface A", "func N(a: Int, b: Int) { }", "func")]
    [InlineData("class A", "let N: Int = if a { 1 } else { 2 }", "let")]
    [InlineData("class A", "let N: Int get() { return 1 }", "let")]
    [InlineData("class A", "let N: Int { func F() { } }", "let")]
    [InlineData("class A", "var N: Int { get() = 5 }", "var")]
    [InlineData("class A", "let N: Map<String, List<(Int, Int) -> Int>> = Map<String, Int>()", "let")]
    [InlineData("class A", "let N: Int by lazy(1) { 5 }", "let")]
    [InlineData("class A", "let N = listOf(1).Map { it + 1 }", "let")]
    [InlineData("class A", "let N = object : I { let X: Int = 1 }", "let")]
    [InlineData("class A", "private Int N = 5", "private", false)]
    [InlineData("class A", "public Int N(Int a, Int b) { }", "public", false)]
    public void DeclarationAfterATypeHeaderOnItsLine_IsAnErrorNodeOfItsOwn(string header, string text, string at, bool hasKeyword = true)
    {
        var declarations = $"{header} {text}";
        var topLevel = ParseWithOneErrorAfterHeader("", "\nfunc G() { }", "declarations");
        var nested = ParseWithOneErrorAfterHeader("class Outer { ", "\nfunc G() { } }", "members");
        var block = ParseWithOneErrorAfterHeader("func F() { ", "\nG() }", "statements");

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(nested.Declarations)).Members })
        {
            Assert.Equal(3, nodes.Length);
            Assert.Equal(["A", "N"], nodes.Take(2).Select(static node => Assert.IsType<ErrorNode>(node).Declaration?.Names[^1].Token.Value));
            Assert.IsType<FunctionDeclaration>(nodes[2]);
        }

        var statements = BodyOf(Assert.Single(block.Declarations)).Statements;
        Assert.Equal(3, statements.Length);
        Assert.Equal(["A", "N"], statements.Take(2).Select(static statement =>
            Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(statement).Expression).Declaration?.Names[^1].Token.Value));

        // Without a keyword, the text starts no declaration that a separator could be missing before.
        CompilationUnit ParseWithOneErrorAfterHeader(string before, string after, string items) => ParseWithOneError(
            $"{before}{declarations}{after}",
            hasKeyword ? "SILK1006" : "SILK1002",
            hasKeyword ? $"Consecutive {items} on a line must be separated by ';' or a newline" : $"Unexpected '{at}'",
            at,
            before.Length + header.Length + 1);
    }

    [Theory]
    [InlineData("class A let N: Int)\n{\n    func F() { }\n}")]
    [InlineData("class A(let N Int)\n{\n    func F() { }\n}")]
    [InlineData("public class A let N: Int, let M: Int\n{\n    init { }\n}")]
    [InlineData("class A(let N Int = F({ 1 }))\n{\n    init { }\n}")]
    [InlineData("class A let N: () -> Int = { 1 })\n{\n    init { }\n}")]
    [InlineData("class A let N: Int = if a { 1 } else { 2 }, let M: Int)\n{\n    init { }\n}")]
    [InlineData("class A N: Int)\n{\n    func F() { }\n}")]
    [InlineData("struct A N: Int)\n{\n    func F() { }\n}")]
    [InlineData("class A foo\n{\n    func F() { }\n}")]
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
    [InlineData("class A N: () -> Int =\n{ 1 })\n{\n    init { }\n}")]
    [InlineData("func X f: () -> Int =\n{ 1 })\n{\n    G()\n}")]
    [InlineData("func X f: () -> Int =\n{ 1 }, Int n)\n{\n    G()\n}")]
    [InlineData("func X\n{\n    G()\n}")]
    [InlineData("func\n{\n    G()\n}")]
    [InlineData("func X() foo\n{\n    G()\n}")]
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

    [Theory]
    [InlineData("class A(let N Int) { } x")]
    [InlineData("class A N: Int) { }")]
    [InlineData("class A { } N: Int)")]
    [InlineData("func X(Int n) { G() }")]
    [InlineData("func X(Int n)\n{\n    G()\n}")]
    [InlineData("func X(Int n) = 1")]
    [InlineData("func X(Int n) => 1")]
    [InlineData("func X(): Int = 1 foo")]
    [InlineData("func X() foo = 1")]
    [InlineData("func X(): Int foo => 1")]
    [InlineData("func X(Int n);")]
    [InlineData("func X(Int n)\nlet a = 1")]
    [InlineData("while a b\n{\n    G()\n}")]
    [InlineData("while a b {\n    G()\n}")]
    [InlineData("catch e: E\n{\n    G()\n}")]
    [InlineData("for (i in a) {\n    G()\n}")]
    public void BlockFurtherDownFromABrokenHeaderInABlock_IsAStatementOfItsOwn(string before)
    {
        const string block = "{ G() }";
        var source = $"func F() {{\n{before}\n{block}\n}}";
        var last = BodyOf(Assert.Single(Parse(source).Declarations)).Statements[^1];

        Assert.IsType<LambdaExpression>(Assert.IsType<ExpressionStatement>(last).Expression);
        Assert.Equal(source.LastIndexOf(block, StringComparison.Ordinal), last.Span.Start);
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

    /// <summary>
    /// A keyword as the name of what follows a header starts no declaration of its own.
    /// </summary>
    [Theory]
    [InlineData("let class: Int = 1", "class")]
    [InlineData("let func: Int { }", "func")]
    [InlineData("private var enum: Int = 1", "enum")]
    [InlineData("let var = 1", "var")]
    [InlineData("let object: Int = 1", "object")]
    [InlineData("let init: Int = 1", "init")]
    [InlineData("var subscript: Int = 1", "subscript")]
    [InlineData("func class(a: Int) { }", "class")]
    [InlineData("func init(a: Int) { }", "init")]
    [InlineData("let class", "class")]
    [InlineData("let init", "init")]
    [InlineData("let init { get }", "init")]
    [InlineData("let class { get }", "class")]
    [InlineData("func class<T>(a: T) { }", "class")]
    [InlineData("class func { }", "func")]
    [InlineData("enum class { X }", "class")]
    public void KeywordAsANameAfterATypeHeader_IsOneError(string text, string name)
    {
        const string Header = "class A ";
        const string Outer = "class Outer { ";
        var at = text.Split(' ')[0];
        var topLevel = ParseWithOneError($"{Header}{text}\nfunc G() {{ }}", "SILK1006",
            "Consecutive declarations on a line must be separated by ';' or a newline", at, Header.Length);
        var nested = ParseWithOneError($"{Outer}{Header}{text}\nfunc G() {{ }} }}", "SILK1006",
            "Consecutive members on a line must be separated by ';' or a newline", at, Outer.Length + Header.Length);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(nested.Declarations)).Members })
        {
            Assert.Equal(3, nodes.Length);
            Assert.Equal("A", Assert.IsType<ErrorNode>(nodes[0]).Declaration?.Name?.Value);
            var declaration = Assert.IsType<ErrorNode>(nodes[1]);
            Assert.Equal(text.Length, declaration.Span.Length);
            Assert.Equal(
                new TextSpan(declaration.Span.Start + text.IndexOf(name, StringComparison.Ordinal), name.Length),
                declaration.Declaration?.Name?.Span);
        }
    }

    [Theory]
    [InlineData("class A let N: Int, let M: Int { } let x: Int = 1", "\nfunc G() { }")]
    [InlineData("class A let N: Int, let M: Int", "\nfunc G(a: Int) { }")]
    [InlineData("class A let N: Int,", "\npublic func G() { }")]
    [InlineData("class A let N: Int,", " func G() { }")]
    [InlineData("class A let N: Int = F(1,", "\npublic func G() { }", "SILK1006", "Consecutive declarations on a line must be separated by ';' or a newline")]
    public void ParametersWithoutParentheses_EndAtTheNextDeclaration(
        string declaration, string next, string id = "SILK1002", string message = "Unexpected 'let'")
    {
        var unit = ParseWithOneError($"{declaration}{next}", id, message, "let");

        Assert.IsType<ErrorNode>(unit.Declarations[0]);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[^1]);
    }

    [Fact]
    public void ParametersAfterATypeHeaderInABlock_AreOneErrorStatementWithTheBody()
    {
        const string declaration = "class A let N: Int,\n    let M: Int) { let P: Int = 1 }";
        var source = $"func F() {{\n{declaration}\nG()\n}}";

        var statements = BodyOf(Assert.Single(ParseWithOneError(source, "SILK1002", "Unexpected 'let'", "let").Declarations)).Statements;

        Assert.Equal(2, statements.Length);
        AssertAbandoned(statements[0], source, declaration);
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
    public void ModifierAfterATypeHeader_LeavesTheDeclarationOnTheNextLine()
    {
        var unit = ParseWithOneError("class A private\nfunc G() { }", "SILK1002", "Unexpected 'private'", "private");

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal("class A private".Length, Assert.IsType<ErrorNode>(abandoned).Span.Length),
            next => Assert.Empty(Assert.IsType<FunctionDeclaration>(next).Modifiers));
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

    [Theory]
    [InlineData("object : I { func g() { } }")]
    [InlineData("object { func g() { } }")]
    [InlineData("extension + 1")]
    public void ObjectExpressionOrNameInAFailedMember_StartsNoMember(string expression)
    {
        var source = $"class C {{\n    let P: Int = 1\n    2 {expression}\n    func h() {{ }}\n}}";

        var unit = ParseWithOneError(source, "SILK1014", "Expected member declaration", $"2 {expression}");

        Assert.Equal(3, Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members.Length);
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
    [InlineData("class P(y Int = 1, f: F = { 1 },\nlet z: Int {\n}")]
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

    [Theory]
    [InlineData("init() { }")]
    [InlineData("subscript(i: Int): Int { get() = i }")]
    [InlineData("func F() { }")]
    public void MemberAfterTheBodyOfATypeWithoutACloseParen_IsKept(string member)
    {
        foreach (var separator in (string[])["\n", " "])
        {
            var unit = ParseWithOneError($"class C {{ class P(y: Int {{ }}{separator}{member} }}", "SILK1001", "Expected ')', got '{'", "{", 25);

            Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
                abandoned => Assert.IsType<ErrorNode>(abandoned),
                next => Assert.IsNotType<ErrorNode>(next));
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
    /// The <c>}</c> of a member whose <c>{</c> is missing belongs to the member, because the file closes one
    /// brace more than it opens. The members after it stay in the type.
    /// </summary>
    [Theory]
    [InlineData("    func F() Print(1) }", "SILK1014", "Expected member declaration", "Print(1)")]
    [InlineData("    mutating func F(): Int return 1 }", "SILK1014", "Expected member declaration", "return 1")]
    [InlineData("    func F() if a { Print(1) } else { Print(2) } }", "SILK1014", "Expected member declaration", "if a { Print(1) } else { Print(2) }")]
    [InlineData("    func F() if a Print(1) } else Print(2) }", "SILK1014", "Expected member declaration", "if a Print(1)")]
    [InlineData("    func F() if a Print(1) } else { Print(2) } }", "SILK1014", "Expected member declaration", "if a Print(1)")]
    [InlineData("    func F(): } Int = } 1", "SILK1003", "Expected type, got '}'", "}")]
    [InlineData("    func F(x Int) }", "SILK1012", "Expected ':' after parameter name", "Int")]
    [InlineData("    init(x: Int) Print(x) }", "SILK1001", "Expected '{', got 'Print'", "Print")]
    [InlineData("    init(f: F = { 1 }) if a { Print(1) } }", "SILK1001", "Expected '{', got 'if'", "if")]
    [InlineData("    let X: Int\n        get() return 1 }", "SILK1001", "Expected '{', got 'return'", "return")]
    [InlineData("    var X: Int\n        get() return 1 }\n        private set(v) { Print(v) }", "SILK1001", "Expected '{', got 'return'", "return")]
    [InlineData("    var X: Int\n        get() return 1 }\n        set(v) Print(v) }", "SILK1001", "Expected '{', got 'return'", "return")]
    [InlineData("    subscript(i: Int): Int get() = i }", "SILK1001", "Expected '{', got 'get'", "get")]
    [InlineData("    let X: Any = object if a { Print(1) } }", "SILK1012", "Expected '{' after 'object' header", "if")]
    [InlineData("    enum E A, B }", "SILK1001", "Expected '{', got 'A'", "A")]
    [InlineData("    class B Print(1) }", "SILK1014", "Expected member declaration", "Print(1)")]
    [InlineData("    init()\n        Print(1)\n        Print(2)\n    }", "SILK1001", "Expected '{', got 'Print'", "Print")]
    [InlineData("init()\nPrint(1)\n}", "SILK1001", "Expected '{', got 'Print'", "Print")] // Lines that are not indented show nothing.
    public void MemberWithAMissingOpenBrace_TakesItsCloseBrace(string member, string id, string message, string at)
    {
        foreach (var type in (string[])["class C", "struct C", "interface C", "object C", "extension C"])
        {
            var source = $"{type} {{\n{member}\n    func G() {{ }}\n}}\nfunc H() {{ }}";

            var unit = ParseWithOneError(source, id, message, at, source.IndexOf(at, type.Length + 3, StringComparison.Ordinal));

            Assert.Collection(unit.Declarations,
                declaration => AssertMembers(MembersOf(declaration)),
                last => Assert.IsType<FunctionDeclaration>(last));
        }

        void AssertMembers(ImmutableArray<SyntaxNode> members) => Assert.Collection(members,
            abandoned => Assert.Equal(member.Trim().Length, Assert.IsType<ErrorNode>(abandoned).Span.Length),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    /// <summary>
    /// The braces of the statements in a broken member are not its body, wherever in its header the first error is.
    /// </summary>
    [Theory]
    [InlineData("func")]
    [InlineData("func F")]
    [InlineData("func F<T")]
    [InlineData("func F(x: Int")]
    [InlineData("func F(x: Int = 1")]
    [InlineData("func F(x Int)")]
    [InlineData("func F(x Int): Int")]
    [InlineData("func F():")]
    [InlineData("func F<T>() where T")]
    [InlineData("init")]
    [InlineData("init(")]
    [InlineData("init(x")]
    [InlineData("init(x: Int")]
    [InlineData("init(f: F = { 1 }")]
    [InlineData("init(x: Int = F(1) { 1 }")]
    [InlineData("init(x: Int = F(1) { 1 }, y: Int")]
    [InlineData("init(x: A = object { }")]
    [InlineData("init(x: A = object: I { let X: Int = 1 }, y: Int")]
    [InlineData("init(x Int, y: A = object: I { }")]
    [InlineData("init(x Int, y: Int = F(1) { 1 }, z: Int")]
    [InlineData("init(x: Int = if a { 1 } else { 2 }, y Int)")]
    [InlineData("subscript(i: Int")]
    [InlineData("subscript(i: Int):")]
    [InlineData("let X:")]
    [InlineData("let X Int =")]
    [InlineData("var X: Int get(")]
    [InlineData("var X: Int set(v")]
    [InlineData("var X: = a.")]
    [InlineData("public Int F()")]
    [InlineData("var X: = 1 get()")]
    [InlineData("var X: = 1 get() { return 1 } private set(v)")]
    [InlineData("var X: = 1 get() { return 1 } set")]
    [InlineData("class")]
    [InlineData("class B(x: Int")]
    [InlineData("class B:")]
    [InlineData("struct B(let X Int")]
    [InlineData("interface B<T")]
    [InlineData("object")]
    [InlineData("enum")]
    [InlineData("enum E:")]
    [InlineData("extension")]
    public void MemberWithoutABody_TakesItsCloseBraceAfterStatementsWithBraces(string header)
    {
        string[] statements =
        [
            "if a { Print(1) }",
            "if (a) { Print(1) } else { Print(2) }",
            "for i in 0..<3 { Print(i) }",
            "while a { Print(1) }",
            "when a { 1 -> Print(1) }",
            "when { a -> Print(1) }",
            "do { Print(1) } while a",
            "try { Print(1) } catch (e: E) { Print(2) }",
            "if a { Print(\"${F({ 1 })}\") }\n        Print(2)",
            "if a\n        {\n            Print(1)\n        }",
        ];
        foreach (var statement in statements)
        {
            foreach (var separator in (string[])[" ", "\n        "])
            {
                var member = $"{header}{separator}{statement}\n    }}";
                var source = $"class C {{\n    {member}\n    func G() {{ }}\n}}\nfunc H() {{ }}";
                var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

                var unit = parser.Parse();

                Assert.True(parser.Diagnostics.Count() == 1, $"{source}\n{string.Join("\n", parser.Diagnostics.Select(static diagnostic => diagnostic.Message))}");
                Assert.Equal(2, unit.Declarations.Length);
                Assert.Collection(MembersOf(unit.Declarations[0]),
                    abandoned => Assert.Equal(member.Length, Assert.IsType<ErrorNode>(abandoned).Span.Length),
                    next => Assert.IsType<FunctionDeclaration>(next));
            }
        }
    }

    /// <summary>
    /// On the line after a <c>.</c>, a keyword is no member name, so it starts a statement or an accessor there
    /// too, and the braces after or before it are no body of the member.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = a.\n    self.Each { }", "SILK1007", "Expected member name", "self")]
    [InlineData("func F(): Int = a?.\n    return Each { }", "SILK1007", "Expected member name", "return")]
    [InlineData("func F(): A.\n    super.Each { }", "SILK1011", "Expected identifier after '.'", "super")]
    [InlineData("let X: Int = ) { } a.\n    get() = 1", "SILK1002", "Unexpected ')'", ")")]
    [InlineData("var X: Int = ) { } a?.\n    set(v) = 1", "SILK1002", "Unexpected ')'", ")")]
    public void MemberWithALineThatEndsInADot_TakesItsCloseBrace(string text, string id, string message, string at)
    {
        var member = $"{text}\n    }}";

        var unit = ParseWithOneError(
            $"class C {{\n    {member}\n    func G() {{ }}\n}}\nfunc H() {{ }}", id, message, at,
            "class C {\n    ".Length + (at == ")" ? text.IndexOf(") {", StringComparison.Ordinal) : text.IndexOf(at, StringComparison.Ordinal)));

        Assert.Equal(2, unit.Declarations.Length);
        Assert.Collection(MembersOf(unit.Declarations[0]),
            abandoned => Assert.Equal(member.Length, Assert.IsType<ErrorNode>(abandoned).Span.Length),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    /// <summary>
    /// An identifier on the line after a <c>.</c> is a member name, as on the line of the dot, and starts no statement.
    /// </summary>
    [Theory]
    [InlineData("a.b.Each { }")]
    [InlineData("a.\n    b.Each { }")]
    [InlineData("a?.\n    b.Each { }")]
    public void IdentifierOnTheLineAfterADotInABrokenMember_StartsNoStatement(string text)
    {
        var source = $"class C {{\n    func F(): Int = ) {text}\n    }}\n    func G() {{ }}\n}}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        // The braces count as the body of F, so the '}' after them closes the type.
        Assert.Equal(["Unexpected ')'", "Unexpected '}'"], parser.Diagnostics.Select(static diagnostic => diagnostic.Message));
        Assert.IsType<ErrorNode>(Assert.Single(MembersOf(unit.Declarations[0])));
    }

    [Theory]
    [InlineData("class C {\n    func F() Print(1) }\n}")] // The last member.
    [InlineData("class C { func F() Print(1) } func G() { } }")]
    [InlineData("class C\n{\n    func F()\n    {\n    }\n    func G() Print(1) }\n}")]
    [InlineData("class C {\n    class D {\n        func F() Print(1) }\n    }\n    func G() { }\n}")]
    [InlineData("class C {\n    let S: String = \"${F({ 1 })}\"\n    func F() Print(1) }\n}")]
    [InlineData("class C {\n    let X: Any = object {\n        func F() Print(1) }\n        func G() { }\n    }\n}")]
    public void MemberWithAMissingOpenBrace_LeavesTheTypeItsCloseBrace(string type)
    {
        var unit = ParseWithOneError($"{type}\nfunc H() {{ }}", "SILK1014", "Expected member declaration", "Print(1)");

        Assert.Collection(unit.Declarations,
            declaration => Assert.Equal(new TextSpan(0, type.Length), Assert.IsType<ClassDeclaration>(declaration).Span),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    /// <summary>
    /// Each <c>}</c> taken into a member, and each extra one between the declarations, is counted once.
    /// </summary>
    [Fact]
    public void MembersWithAMissingOpenBrace_EachTakeTheirCloseBrace()
    {
        const string source = """
            }
            class C {
                func F() Print(1) }
                init(x: Int) Print(x) }
                func G() { }
            }
            class D {
                func F() Print(2) }
                func G() { }
            }
            """;
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal([1, 3, 4, 8], parser.Diagnostics.Select(diagnostic => SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start).Line));
        Assert.Collection(unit.Declarations,
            stray => Assert.IsType<ErrorNode>(stray),
            first => Assert.Equal([typeof(ErrorNode), typeof(ErrorNode), typeof(FunctionDeclaration)], MembersOf(first).Select(static member => member.GetType())),
            second => Assert.Equal([typeof(ErrorNode), typeof(FunctionDeclaration)], MembersOf(second).Select(static member => member.GetType())));
    }

    [Fact]
    public void ExtraCloseBracesAfterAMemberWithAMissingOpenBrace_AreTakenToo()
    {
        var unit = ParseWithOneError(
            "class C {\n    func F() Print(1) } }\n    func G() { }\n}\nfunc H() { }", "SILK1014", "Expected member declaration", "Print(1)");

        Assert.Collection(unit.Declarations,
            type => Assert.Equal([typeof(ErrorNode), typeof(FunctionDeclaration)], MembersOf(type).Select(static member => member.GetType())),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    [Fact]
    public void MemberOnTheLineOfTheCloseBraceOfABrokenOne_IsKept()
    {
        var unit = ParseWithOneError(
            "class C {\n    func F() Print(1) } let X: Int = 1\n    func G() { }\n}", "SILK1014", "Expected member declaration", "Print(1)");

        Assert.Equal(
            [typeof(ErrorNode), typeof(PropertyDeclaration), typeof(FunctionDeclaration)],
            MembersOf(Assert.Single(unit.Declarations)).Select(static member => member.GetType()));
    }

    [Fact]
    public void TextOnTheLineAfterTheCloseBraceOfABrokenMember_IsAnErrorOfItsOwn()
    {
        const string source = "class C {\n    func F() Print(1) }\n    bar baz\n    func G() { }\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(
            [source.IndexOf("Print", StringComparison.Ordinal), source.IndexOf("bar", StringComparison.Ordinal)],
            parser.Diagnostics.Select(static diagnostic => diagnostic.Span.Start));
        Assert.Equal(
            [typeof(ErrorNode), typeof(ErrorNode), typeof(FunctionDeclaration)],
            MembersOf(Assert.Single(unit.Declarations)).Select(static member => member.GetType()));
    }

    [Fact]
    public void ExtraCloseBraceBeforeAType_IsNotCountedInTheType()
    {
        const string type = "class C {\nlet X: Int =\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"}}\n{type}\nfunc H() {{ }}")));

        var unit = parser.Parse();

        Assert.Equal(2, parser.Diagnostics.Count());
        Assert.Collection(unit.Declarations,
            stray => Assert.IsType<ErrorNode>(stray),
            declaration => Assert.Equal(new TextSpan(2, type.Length), Assert.IsType<ClassDeclaration>(declaration).Span),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    /// <summary>
    /// A <c>{</c> that is cut off with the string it is in is not one that a later <c>}</c> closes.
    /// </summary>
    [Fact]
    public void BraceCutOffInAnInterpolation_IsNotCounted()
    {
        const string type = "class C {\n    let S: String = \"${F({ 1\"\n    func F() Print(1) }\n    func G() { }\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{type}\nfunc H() {{ }}")));

        var unit = parser.Parse();

        Assert.DoesNotContain(parser.Diagnostics, static diagnostic => diagnostic.Message == "Unexpected '}'");
        Assert.Collection(unit.Declarations,
            declaration => Assert.Equal(new TextSpan(0, type.Length), Assert.IsType<ClassDeclaration>(declaration).Span),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    /// <summary>
    /// An interpolation ends at the first <c>}</c> that closes nothing in it, so a broken member in one takes none.
    /// </summary>
    [Fact]
    public void BrokenMemberInAnInterpolation_TakesNoCloseBrace()
    {
        const string source = "class C {\n    func S(): String = \"${object { let X: Int = }}\"\n    func G() { }\n}\nfunc H() { } }";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(["Unexpected '}'", "Unexpected '}'"], parser.Diagnostics.Select(static diagnostic => diagnostic.Message));
        Assert.Equal(source.Length - 1, parser.Diagnostics.Last().Span.Start);
        Assert.Equal([typeof(FunctionDeclaration), typeof(FunctionDeclaration)], MembersOf(unit.Declarations[0]).Select(static member => member.GetType()));
    }

    [Fact]
    public void BrokenMemberAfterOneThatTookTheExtraCloseBrace_LeavesTheTypeItsOwn()
    {
        const string type = "class C {\nfunc F() Print(1) }\nlet X: Int =\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{type}\nfunc H() {{ }}")));

        var unit = parser.Parse();

        Assert.Equal(["Expected member declaration", "Unexpected '}'"], parser.Diagnostics.Select(static diagnostic => diagnostic.Message));
        Assert.Collection(unit.Declarations,
            declaration => Assert.Equal(new TextSpan(0, type.Length), Assert.IsType<ClassDeclaration>(declaration).Span),
            last => Assert.IsType<FunctionDeclaration>(last));
    }

    /// <summary>
    /// When the lines show that the <c>}</c> after a broken member closes the type, the extra one is a later one.
    /// </summary>
    [Theory]
    [InlineData("class C {\n    let X: Int =\n}")]
    [InlineData("class C {\n    foo\n}")]
    [InlineData("class C {\n    func F() Print(1)\n}")]
    [InlineData("class C { func F() Print(1) }")]
    [InlineData("class C {\n    let X: Int = }")]
    [InlineData("class C {\n    class D {\n        let X: Int =\n    }\n}")]
    [InlineData("class C {\n    class D { let X: Int = }\n}")]
    [InlineData("class C(\n    let A: Int,\n    var B: Int) {\n    let X: Int =\n}")] // The '{' is on a deeper line than the type.
    [InlineData("public class C(\n        let A: Int) {\n    let X: Int =\n}")]
    [InlineData("class C\n    : I {\n    let X: Int =\n}")]
    [InlineData("class C<T>\n    where T : class {\n    let X: Int =\n}")]
    [InlineData("class C\n    {\n    let X: Int =\n}")]
    [InlineData("class C {\n    func F() { }\nfoo }")] // Only the broken member is not indented.
    public void ExtraCloseBraceInALaterDeclaration_IsNotTheOneAfterABrokenMember(string type)
    {
        var source = $"{type}\nfunc H() {{ }} }}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(2, parser.Diagnostics.Count());
        Assert.Contains(parser.Diagnostics, diagnostic => diagnostic.Message == "Unexpected '}'" && diagnostic.Span.Start == source.Length - 1);
        Assert.Collection(unit.Declarations,
            declaration => Assert.Equal(new TextSpan(0, type.Length), Assert.IsType<ClassDeclaration>(declaration).Span),
            function => Assert.IsType<FunctionDeclaration>(function),
            stray => Assert.IsType<ErrorNode>(stray));
    }

    [Fact]
    public void CloseBraceThatStartsALineNoDeeperThanTheType_ClosesTheType()
    {
        const string type = "class C {\n    let X: Int =\n}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{type} func H() {{ }} }}")));

        var unit = parser.Parse();

        Assert.Equal(new TextSpan(0, type.Length), Assert.IsType<ClassDeclaration>(unit.Declarations[0]).Span);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    /// <summary>
    /// Which <c>}</c> is the extra one after a member with a body is not known: the first one closes the type.
    /// </summary>
    [Theory]
    [InlineData("func F() { }")]
    [InlineData("func F(x Int) { }")]
    public void ExtraCloseBraceAfterAMemberWithABody_ClosesTheType(string member)
    {
        var type = $"class C {{\n    {member} }}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{type}\n    func G() {{ }}\n}}")));

        var unit = parser.Parse();

        Assert.Equal("Unexpected '}'", parser.Diagnostics.Last().Message);
        Assert.Equal(new TextSpan(0, type.Length), unit.Declarations[0].Span);
    }

    /// <summary>
    /// A <c>{</c> of the member itself is told from those of a default value, of the accessor before it, and
    /// after a keyword used as a name. The member then has a body, so an extra <c>}</c> closes the type.
    /// </summary>
    [Theory]
    [InlineData("init(x: Int = if a { 1 } else { 2 }, y Int) { Print(1) }")]
    [InlineData("func F(x: Int = if a { 1 } else { 2 } + 1, y: Int { Print(1) }")]
    [InlineData("func F(x: Int = if a { 1 } else { 2 } + 1: Int { Print(1) }")]
    [InlineData("func F(x: Int = if a { 1 } else { 2 }\n        vararg y: Int { Print(1) }")]
    [InlineData("func F(x Int, y: Int = if a { 1 } else { 2 } + 1, z: Int { Print(1) }")]
    [InlineData("func F\n        (x Int) { Print(1) }")]
    [InlineData("init\n        (x Int) { Print(1) }")]
    [InlineData("var X: = 1\n        get\n        () { return 1 }")]
    [InlineData("class B(x Int): I\n        by i { let X: Int = 1 }")]
    [InlineData("func F(x Int): (Int)\n        -> Int { Print(1) }")]
    [InlineData("class B(x Int): I\n        J { let X: Int = 1 }")]
    [InlineData("func F<T\n        U>(x: Int) { Print(1) }")]
    [InlineData("interface B<T\n        U, V> { func F() }")]
    [InlineData("func F(x Int)\n        Int? { return 1 }")]
    [InlineData("func F x: Int = if a { 1 } else { 2 }, y: Int) { Print(1) }")]
    [InlineData("func F x: Int = if a { 1 } else { 2 }) { Print(1) }")]
    [InlineData("func F(x: Int = 1\n        + 2 { Print(1) }")]
    [InlineData("func F(x Int, y: Int = a ??\n        b.C { Print(1) }")]
    [InlineData("var X: Int get() { return 1 } get")]
    [InlineData("var X: Int get() = 1 set(v) { Print(v) } private set")]
    [InlineData("func if(x Int) { Print(1) }")]
    [InlineData("public Int F() { Print(1) }")]
    [InlineData("func F<if>(x Int) { Print(1) }")]
    [InlineData("func F(x Int): Foo<if> { Print(1) }")]
    [InlineData("class B(x Int): do.I { let X: Int = 1 }")]
    [InlineData("init(x: Int = if a { 1 } else { 2 } { Print(1) }")] // The ')' is missing.
    [InlineData("func F(x: Int = if a { 1 } else { 2 }, y: Int { Print(1) }")]
    [InlineData("func F(x: Int = if a { 1 } else { 2 } : Int { Print(1) }")]
    [InlineData("init(x: Int { if a { Print(1) } }")]
    [InlineData("init { Print(1) ) }")]
    [InlineData("func if(x: Int) { Print(1) }")]
    [InlineData("func when() { Print(1) }")]
    [InlineData("init(if: Int { Print(1) }")]
    [InlineData("init(x Int): self.if(x) { Print(1) }")]
    [InlineData("class if { let X: Int = 1 }")]
    [InlineData("enum when { A, B }")]
    [InlineData("func E() { }\n    object B: { let X: Int = 1 }")]
    [InlineData("func E() { }\n    extension Int: { func F() { } }")]
    [InlineData("func F(\n        x Int,\n        y: Int\n    ): Int { return 1 }")]
    [InlineData("func F(x Int): (Int) ->\n        Int { return 1 }")]
    [InlineData("var X: = if a { 1 } else { 2 } get() { return 1 }")]
    [InlineData("var if Int get() { return 1 }")]
    [InlineData("var X: = 1\n        get() { return 1 }\n        private set")]
    public void ExtraCloseBraceAfterABrokenMemberWithABody_ClosesTheType(string member)
    {
        var type = $"class C {{\n    {member} }}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{type}\n    func G() {{ }}\n}}")));

        var unit = parser.Parse();

        Assert.Equal("Unexpected '}'", parser.Diagnostics.Last().Message);
        Assert.Equal(new TextSpan(0, type.Length), unit.Declarations[0].Span);
    }

    /// <summary>
    /// A statement that starts with no keyword has braces too, in a lambda or an <c>object</c>.
    /// </summary>
    [Theory]
    [InlineData("init\n        a.F(1) { Print(1) }")]
    [InlineData("init(x: Int\n        a.F(1) { Print(1) }")]
    [InlineData("init(x Int)\n        a\n            .F(1) { Print(1) }\n            .F(2) { Print(2) }")]
    [InlineData("func F(x Int): Int\n        return object { }")]
    [InlineData("func F(x Int): Int??\n        return object { }")]
    [InlineData("func F(x Int): List<Int>\n        a.F(1) { Print(1) }")]
    [InlineData("subscript\n        a.F(1) { Print(1) }")]
    [InlineData("init(x Int)\n        \"a\".F(1) { Print(1) }")]
    [InlineData("init(x: Int\n        return F(1) { 1 }")]
    [InlineData("init(x: Int = a. if true { Print(1) }")]
    [InlineData("init(x: Int = a.\n        if true { Print(1) }")]
    [InlineData("func F(x: Int = a?.\n        for i in 0..<3 { Print(1) }")]
    [InlineData("var X: = a.\n        while true { Print(1) }")]
    [InlineData("var X: Int get() = F(1) { 1 } get")]
    [InlineData("init if a) { Print(1) }")]
    [InlineData("var X: = 1\n        get()\n        a.F(1) { Print(1) }")]
    public void MemberWithoutABody_TakesItsCloseBraceAfterALineWithBraces(string member)
    {
        member = $"{member}\n    }}";
        var source = $"class C {{\n    {member}\n    func G() {{ }}\n}}\nfunc H() {{ }}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Single(parser.Diagnostics);
        Assert.Collection(MembersOf(unit.Declarations[0]),
            abandoned => Assert.Equal(member.Length, Assert.IsType<ErrorNode>(abandoned).Span.Length),
            next => Assert.IsType<FunctionDeclaration>(next));
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
    }

    /// <summary>
    /// The <c>}</c> of a statement whose <c>{</c> is missing belongs to the statement, because the file closes one
    /// brace more than it opens. The body, the members after it and the declarations after them stay whole.
    /// </summary>
    [Theory]
    [InlineData("if a Print(1) }", "Print")]
    [InlineData("if a\n    Print(1)\n    Print(2)\n}", "Print")]
    [InlineData("if a Print(1)\n    Print(2)\n}", "Print")]
    [InlineData("if a\n    Print(1) }", "Print")]
    [InlineData("if a Print(1); Print(2) }", "Print")]
    [InlineData("if a Print(1) } else { Print(2) }", "Print")]
    [InlineData("if a Print(1) } else Print(2) }", "Print")]
    [InlineData("if a Print(1) } else if b { Print(2) } else Print(3) }", "Print")]
    [InlineData("if a { Print(1) } else Print(2) }", "Print(2)")]
    [InlineData("if a\n    Print(1)\n}\nelse\n    Print(2)\n}", "Print")]
    [InlineData("if a if b Print(1) } }", "if b")]
    [InlineData("if a if b { Print(1) } }", "if b")]
    [InlineData("if a Print({ 1 }) }", "Print")]
    [InlineData("if a Print(\"${F({ 1 })}\") }", "Print")]
    [InlineData("if a Print(1) } Print(2)", "Print")]
    [InlineData("if a > }", "}", "SILK1002", "Unexpected '}'")]
    [InlineData("if a\n}", "}")]
    [InlineData("while a Print(1) }", "Print")]
    [InlineData("x@ while a Print(1) }", "Print")]
    [InlineData("for i in 0..<3 Print(i) }", "Print")]
    [InlineData("for (i, j) in a\n    Print(i)\n}", "Print")]
    [InlineData("do Print(1) } while a", "Print")]
    [InlineData("do\n    Print(1)\n}\nwhile a", "Print")]
    [InlineData("when a 1 -> Print(1) }", "1")]
    [InlineData("when a 1 -> Print(1); else -> Print(2) }", "1")]
    [InlineData("when a\n    1,\n    2 -> Print(1);\n    is Foo<Int> -> { Print(2) }\n    3 ->\n        Print(3)\n    else -> Print(4)\n}", "1")]
    [InlineData("when a {\n    1 -> if b Print(1) } else { Print(2) }\n    else -> Print(3)\n}", "Print")]
    [InlineData("when a {\n    1 -> if b\n        Print(1)\n    }\n    else -> Print(3)\n}", "Print")]
    [InlineData("when a { 1 -> if b Print(1) }; else -> Print(3) }", "Print")]
    [InlineData("try Print(1) } catch { Print(2) }", "Print")]
    [InlineData("try { Print(1) } catch e: Exception Print(2) }", "Print(2)")]
    [InlineData("try { Print(1) } finally Print(2) }", "Print(2)")]
    [InlineData("let x = if a 1 } else { 2 }", "1")]
    [InlineData("Print(if a 1 } else { 2 })", "1")]
    [InlineData("let x = object\n    func Q() { }\n}", "func", "SILK1012", "Expected '{' after 'object' header")]
    [InlineData("if (a Print(1) }", "Print", "SILK1001", "Expected ')', got 'Print'")]
    [InlineData("if (a\n    Print(1)\n}", "Print", "SILK1001", "Expected ')', got 'Print'")]
    [InlineData("func L() Print(1) }", "Print(1)", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("func L() a.Each { Print(1) } }", "a.Each { Print(1) }", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("class K func Q() { } }", "func", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("class K let X: Int = 1 }", "let", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("struct K init() { } }", "init", "SILK1002", "Unexpected 'init'")]
    public void StatementWithAMissingOpenBrace_TakesItsCloseBrace(string statement, string at, string id = "SILK1001", string? message = null)
    {
        // What comes before the statements of a body, what is after them, and how deep they are.
        (string Before, string After, int Depth)[] bodies =
        [
            ("class C {\n    func F() {", "\n    }\n    func G() { }\n}", 2),
            ("class C\n{\n    func F()\n    {", "\n    }\n    func G() { }\n}", 2),
            ("class C {\n    func F(\n            a: Int,\n            b: Int) {", "\n    }\n    func G() { }\n}", 2),
            ("class C {\n    init(a: Int) {", "\n    }\n    func G() { }\n}", 2),
            ("class C {\n    init {", "\n    }\n    func G() { }\n}", 2),
            ("struct C {\n    var X: Int\n        get() {", "\n        }\n        set(v) { }\n    func G() { }\n}", 3),
            ("class C {\n    func F() {\n        if c {", "\n        } else { }\n    }\n    func G() { }\n}", 3),
            ("class C {\n    func F() {\n        if c { } else {", "\n        }\n    }\n    func G() { }\n}", 3),
            ("class C {\n    func F() {\n        when c {\n            1 -> {", "\n            }\n            else -> 2\n        }\n    }\n    func G() { }\n}", 4),
            ("class C {\n    func F() {\n        c.Each {", "\n        }\n    }\n    func G() { }\n}", 3),
            ("class C {\nfunc F() {", "\n}\nfunc G() { }\n}", 0), // Lines that are not indented show nothing.
        ];
        foreach (var (before, after, depth) in bodies)
        {
            var indentation = $"\n{new string(' ', 4 * depth)}";
            var start = $"{before}{indentation}Print(0){indentation}";
            var type = $"{start}{statement.Replace("\n", indentation, StringComparison.Ordinal)}{indentation}Print(9){after}";

            var unit = ParseWithOneError($"{type}\nfunc H() {{ }}", id, message ?? $"Expected '{{', got '{at.Split('(', ' ')[0]}'", MessageSpan(), type.IndexOf(at, start.Length, StringComparison.Ordinal));

            Assert.Collection(unit.Declarations,
                declaration => Assert.Equal(new TextSpan(0, type.Length), declaration.Span),
                last => Assert.IsType<FunctionDeclaration>(last));
            var members = MembersOf(unit.Declarations[0]);
            Assert.Equal(2, members.Length);
            Assert.IsNotType<ErrorNode>(members[0]);
            Assert.IsType<FunctionDeclaration>(members[1]);
        }

        // Only unexpected text is reported whole. Other errors are at one token.
        string MessageSpan() => id == "SILK1006" ? at : at.Split('(', ' ')[0];
    }

    [Theory]
    [InlineData("if a\nPrint(1); Print(2)\n}\nelse {\nPrint(3)\n}")]
    [InlineData("for i in 0..<3\nif i > 1 { Print(i) }\n}")]
    [InlineData("when a\n1 -> Print(1)\nelse -> Print(2)\n}")]
    [InlineData("if a Print(1) }")]
    public void StatementWithAMissingOpenBrace_IsAbandonedWithItsBody(string statement)
    {
        var source = $"func F() {{\nPrint(0);\n{statement}; Print(8)\nPrint(9)\n}}";
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        var unit = parser.Parse();

        Assert.Single(parser.Diagnostics);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        var body = BodyOf(Assert.Single(unit.Declarations));
        Assert.Collection(body.Statements,
            static first => Assert.IsType<ExpressionStatement>(first),
            broken => AssertAbandoned(broken, source, statement),
            static next => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(next).Expression),
            static last => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(last).Expression));
        Assert.Equal(2, body.Semicolons.Length);
    }

    /// <summary>
    /// Each <c>}</c> belongs to the last statement without its <c>{</c> that is indented no deeper.
    /// </summary>
    [Fact]
    public void StatementsWithMissingOpenBraces_InEachOther_EachTakeTheirCloseBrace()
    {
        const string inner = "if a\n        while b\n            Print(1)\n        }\n        Print(2)\n    }";
        const string source = $"func F() {{\n    {inner}\n    Print(3)\n}}\nfunc H() {{ }}";
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        var unit = parser.Parse();

        Assert.Equal(["Expected '{', got 'while'", "Expected '{', got 'Print'"], parser.Diagnostics.Select(static diagnostic => diagnostic.Message));
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        Assert.Equal(2, unit.Declarations.Length);
        Assert.Collection(BodyOf(unit.Declarations[0]).Statements,
            broken => AssertAbandoned(broken, source, inner),
            static last => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(last).Expression));
    }

    /// <summary>
    /// The members after a missing <c>}</c> are read as statements of the open body. One that only a type or a
    /// property can have is no error of its own there.
    /// </summary>
    [Theory]
    [InlineData("init() { }")]
    [InlineData("init(a: Int, b: Int = 1) {\n        Print(a)\n    }")]
    [InlineData("init { }")]
    [InlineData("private init() { }")]
    [InlineData("init { }\n    init() { }\n    func G() { }\n    public init(a: Int) { }")]
    [InlineData("init() { }; init { }")]
    [InlineData("set(v) { }")]
    [InlineData("private set(v: Int) { }\n    init() { }")]
    [InlineData("private set\n    init() { }")]
    [InlineData("get() = 1\n    let Y: Int = 2")]
    [InlineData("get() {\n        return 1\n    }")]
    [InlineData("subscript(i: Int): Int { get() { return 1 } }")]
    public void MissingCloseBrace_BeforeAMemberThatIsNoStatement_ReportsOneError(string members)
    {
        string[] bodies =
        [
            "func F() {\n        Print(1)",
            "func F() {",
            "func F() {\n        return",
            "func F() {\n        if a {\n            Print(1)\n    }",
            "func F() {\n        if a {\n            Print(1)",
            "init(x: Int) {\n        Print(1)",
            "init {\n        Print(1)",
            "var X: Int\n        get() { return 1",
            "var X: Int\n        get() {\n            return 1\n",
        ];
        foreach (var type in (string[])["class", "struct"])
        {
            foreach (var body in bodies)
            {
                var unit = ParseWithOneError($"{type} A {{\n    {body}\n    {members}\n}}\nfunc Main() {{ }}\n",
                    "SILK1001", "Expected '}', got end of file", "");
                Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations));
            }
        }
    }

    /// <summary>
    /// A declaration that the body of the type before it cannot have is no error when the <c>}</c> of the type is missing.
    /// </summary>
    [Theory]
    [InlineData("struct A {\n    let X: Int = 1", "extension String {\n    func F() { }\n}")]
    [InlineData("struct A {\n    func F() { }", "private extension String { }")]
    [InlineData("struct A {", "extension String { }\nextension Int { }")]
    [InlineData("interface A {\n    func F()", "extension String { }")]
    [InlineData("interface A {\n    func F()", "object B { }")]
    [InlineData("interface A {\n    func F()", "object B")]
    [InlineData("extension Int {\n    func F() { }", "object B {\n    func F() { }\n}")]
    [InlineData("extension Int {\n    func F() { }", "extension String { }")]
    [InlineData("class C {\n    struct A {\n        func F() { }\n}", "extension String { }")]
    [InlineData("struct A {", "extension String {\n    func F() { }")]
    public void MissingCloseBrace_BeforeADeclarationThatTheTypeCannotHave_ReportsOneError(string type, string declaration)
    {
        foreach (var rest in (string[])["", "func Main() { }\n", "class D {\n    extension Int { }\n}\n"])
        {
            var unit = ParseWithOneError($"{type}\n\n{declaration}\n{rest}", "SILK1001", "Expected '}', got end of file", "");
            Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations));
        }
    }

    [Theory]
    [InlineData("struct A {\n    extension String { }\n}", "extension")]
    [InlineData("interface A {\n    object B { }\n}", "object")]
    [InlineData("extension Int {\n    object B { }\n}", "object")]
    [InlineData("class C {\n    struct A {\n        extension String { }\n    }\n}", "extension")]
    public void DeclarationThatTheTypeCannotHave_InAClosedBody_IsReported(string source, string at)
    {
        // The declaration after it lacks its '}', which says nothing about this one.
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{source}\nfunc Main() {{\n")));

        parser.Parse();

        Assert.Equal([("Expected member declaration", source.IndexOf(at, StringComparison.Ordinal)), ("Expected '}', got end of file", source.Length + 15)],
            parser.Diagnostics.Select(static diagnostic => (diagnostic.Message, diagnostic.Span.Start)));
    }

    [Fact]
    public void MissingCloseBrace_BeforeAnInit_LeavesTheErrorsInTheInit()
    {
        const string source = "class A {\n    func F() {\n        Print(1)\n    init(x) { }\n    init() {\n        let = 1\n    }\n}\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        parser.Parse();

        Assert.Equal(["Expected ':' after parameter name", "Expected property name", "Expected '}', got end of file"],
            parser.Diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    /// <summary>
    /// A broken statement may leave a <c>{</c> unmatched in a body that is closed. The member stays in the tree then.
    /// </summary>
    [Theory]
    [InlineData("init() { }")]
    [InlineData("init {\n        init() { }\n    }")]
    [InlineData("private set(v) { }")]
    public void MemberThatIsNoStatement_AfterABraceInABrokenStatement_HoldsItsTokens(string member)
    {
        var source = $"func Main() {{\n    G(1 {{ )\n    {member}\n}}\n";

        var unit = ParseWithOneError(source, "SILK1001", "Expected ')', got '{'", "{", source.IndexOf("{ )", StringComparison.Ordinal));

        Assert.Collection(BodyOf(Assert.Single(unit.Declarations)).Statements,
            broken => AssertAbandoned(broken, source, "G(1 { )"),
            last => AssertAbandoned(last, source, member));
    }

    [Theory]
    [InlineData("init() {\n", "}\n")]
    [InlineData("get() {\n", "}\n")]
    [InlineData("init() {\n", "} )\n")]
    [InlineData("get() {\n", "} let\n")]
    public void ManyMembersInEachOther_AfterAMissingCloseBrace_TakeLinearTime(string member, string end)
    {
        // Reading the tokens of each member again takes minutes.
        const int Count = 10_000;
        var source = $"class A {{\nfunc F() {{\n{string.Concat(Enumerable.Repeat(member, Count))}{string.Concat(Enumerable.Repeat(end, Count))}}}\nfunc Main() {{ }}\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var time = System.Diagnostics.Stopwatch.StartNew();

        Nesting.RunWithEnoughStack(parser.Parse);

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
        Assert.Equal("Expected '}', got end of file", parser.Diagnostics.Last().Message);
        Assert.DoesNotContain(parser.Diagnostics, static diagnostic => diagnostic.Descriptor.Id == "SILK1002");
    }

    /// <summary>
    /// Where no <c>}</c> is missing in the declaration around it, such a member is misplaced.
    /// </summary>
    [Theory]
    [InlineData("init() { }", "init")]
    [InlineData("init(x) { }", "init")]
    [InlineData("private init { }", "private")]
    [InlineData("set(v) { }", "set")]
    [InlineData("subscript(i: Int): Int { get() = 1 }", "subscript")]
    [InlineData("Print(\"${G({ init() { } })}\")", "init")]
    public void MemberThatIsNoStatement_InAClosedBody_IsReported(string member, string at)
    {
        var source = $"class A {{\n    func F() {{\n        {member}\n    }}\n}}\n";
        var unit = ParseWithOneError($"{source}func Main() {{ }}\n", "SILK1002", $"Unexpected '{at}'", at);
        Assert.Equal(2, unit.Declarations.Length);

        // The declaration after it lacks its '}', which says nothing about this one.
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{source}func Main() {{\n")));
        parser.Parse();
        Assert.Equal([$"Unexpected '{at}'", "Expected '}', got end of file"], parser.Diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Theory]
    [InlineData("func F(a: Int): Int = when a {\n        1 -> if b 2 } else { 3 }\n        else -> 4\n    }", "2")]
    [InlineData("let X: Int = when a { 1 -> if b 2 } else { 3 }; else -> 4 }", "2")]
    [InlineData("var X: Int\n        get() = when a {\n            1 -> if b\n                2\n            } else { 3 }\n            else -> 4\n        }", "2")]
    public void ExpressionWithAMissingOpenBrace_InAWhenOfAMember_TakesItsCloseBrace(string member, string at)
    {
        var type = $"class C {{\n    {member}\n    func G() {{ }}\n}}";
        foreach (var source in (string[])[$"{type}\nfunc H() {{ }}", $"{member}\nfunc G() {{ }}"])
        {
            var unit = ParseWithOneError(source, "SILK1001", $"Expected '{{', got '{at}'", at, source.IndexOf(at, StringComparison.Ordinal));

            Assert.Equal(2, unit.Declarations.Length);
            Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
        }
    }

    /// <summary>
    /// Without an extra <c>}</c>, the one after a statement without its <c>{</c> closes the body around it.
    /// </summary>
    [Theory]
    [InlineData("if a Print(1)")]
    [InlineData("if a\n        Print(1)")]
    [InlineData("while a Print(1)")]
    [InlineData("if a Print(1) else Print(2)")]
    [InlineData("when a\n        1 -> Print(1)\n        else -> Print(2)")]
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

    /// <summary>
    /// The <c>-></c> of a function type does not make a declaration an entry of the <c>when</c> before it.
    /// </summary>
    [Theory]
    [InlineData("when a Print(1)\n", "let f: (Int) -> Int = g")]
    [InlineData("when a Print(1); ", "let f: (Int) -> Int = g")]
    [InlineData("when a\n1 -> Print(1)\nelse -> Print(2)\n", "let f: (Int) -> Int = g")]
    [InlineData("let x = when a\n1 -> 1; else -> 2; ", "func L(): (Int) -> Int { }")]
    [InlineData("when a\n1 -> Print(1)\n", "public f: (Int) -> Int = g", 2)]
    public void DeclarationAfterAWhenWithoutItsBraces_IsKept(string statement, string declaration, int errors = 1)
    {
        var source = $"func F() {{\n{statement}{declaration}\n}}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(errors, parser.Diagnostics.Count());
        var body = BodyOf(Assert.Single(unit.Declarations));
        Assert.Equal(2, body.Statements.Length);
        Assert.Equal(new TextSpan(source.IndexOf(declaration, StringComparison.Ordinal), declaration.Length), body.Statements[1].Span);
    }

    /// <summary>
    /// When the lines show that the <c>}</c> after a broken statement closes the body, the extra one is a later one.
    /// </summary>
    [Theory]
    [InlineData("func F() {\n    if a Print(1)\n}")]
    [InlineData("func F() {\n    if a Print(1) }")]
    [InlineData("func F() {\n    if a\n        Print(1)\n}")]
    [InlineData("func F()\n{\n    if a\n        Print(1)\n}")]
    [InlineData("func F(\n        a: Bool,\n        b: Int) {\n    if a\n        Print(1)\n}")]
    [InlineData("func F() {\n    if a {\n        if b Print(1)\n    }\n}")]
    [InlineData("func F() {\n    when a {\n        1 -> if b Print(1)\n    }\n}")]
    [InlineData("func F() {\n    if a Print(1) }\n}")] // It has the one of the function on the next line.
    public void ExtraCloseBraceInALaterDeclaration_IsNotTheOneAfterABrokenStatement(string function)
    {
        var source = $"{function}\nfunc H() {{ }} }}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(new TextSpan(0, function.Length), Assert.IsType<FunctionDeclaration>(unit.Declarations[0]).Span);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
        Assert.Equal("Unexpected '}'", parser.Diagnostics.Last().Message);
        Assert.Equal(source.Length - 1, parser.Diagnostics.Last().Span.Start);
    }

    /// <summary>
    /// Which <c>}</c> is the extra one after a statement with its braces is not known: the first one closes the body.
    /// </summary>
    [Theory]
    [InlineData("if a { Print(1) } }")]
    [InlineData("if a { Print(1) } else { Print(2) } }")]
    [InlineData("if a { Print(1) } $ }")]
    [InlineData("do { Print(1) } while }")]
    [InlineData("a.if Print(1) }")]
    public void ExtraCloseBraceAfterAStatementWithItsBraces_ClosesTheBody(string statement)
    {
        var function = $"func F() {{\n    {statement}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{function}\n    Print(3)\n}}")));

        var unit = parser.Parse();

        Assert.Equal(new TextSpan(0, function.Length), Assert.IsType<FunctionDeclaration>(unit.Declarations[0]).Span);
    }

    /// <summary>
    /// The brackets that are open in the body end with it, so the next line is a statement of its own.
    /// </summary>
    [Fact]
    public void BracketInAStatementWithAMissingOpenBrace_EndsAtItsCloseBrace()
    {
        const string source = "func F() {\n    if a Print((1 }\n    let x = 1\n}";

        var unit = ParseWithOneError(source, "SILK1001", "Expected '{', got 'Print'", "Print");

        Assert.Collection(BodyOf(Assert.Single(unit.Declarations)).Statements,
            broken => AssertAbandoned(broken, source, "if a Print((1 }"),
            static next => Assert.IsType<LocalDeclarationStatement>(next));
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

    [Fact]
    public void LineInAStringAfterABracketThatNeverCloses_StartsNoDeclaration()
    {
        const string source = "foo(\"\"\"${\nfunc H() {\nfunc Main() { }\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal("Unexpected 'foo'", Assert.Single(parser.Diagnostics, static d => d.Descriptor.Id != "SILK0002").Message);
        Assert.IsType<ErrorNode>(Assert.Single(unit.Declarations));
    }

    [Fact]
    public void ConstructorParameterOnItsOwnLine_AfterAFailedOne_StartsNoMember()
    {
        const string member = "class B(let 1: Int,\nlet X: Int\n{ }";

        var unit = ParseWithOneError($"class A {{\n{member}\n}}", "SILK1007", "Expected parameter name", "1");

        var error = Assert.IsType<ErrorNode>(Assert.Single(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members));
        Assert.Equal(new TextSpan("class A {\n".Length, member.Length), error.Span);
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

    [Theory]
    [InlineData("var A: Int = F(5", "SILK1001", "Expected ')', got 'var'", "var B")]
    [InlineData("func A(x: Int { }", "SILK1001", "Expected ')', got '{'", "{ }")]
    [InlineData("func A(", "SILK1007", "Expected parameter name", "var B")]
    public void ParameterOrArgumentListThatNeverCloses_IsNotClosedByAStrayInALaterMember(string member, string id, string message, string at)
    {
        var source = $"class C {{\n{member}\nvar B: Int = 0\nfunc G(): Int = F(2))\nvar D: Int = 0\n}}";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Equal(2, parser.Diagnostics.Count());
        var first = parser.Diagnostics.First();
        Assert.Equal((id, message), (first.Descriptor.Id, first.Message));
        Assert.Equal(source.IndexOf(at, StringComparison.Ordinal), first.Span.Start);
        Assert.Equal(source.IndexOf("))", StringComparison.Ordinal) + 1, parser.Diagnostics.Last().Span.Start);
        var names = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members
            .OfType<PropertyDeclaration>().Select(static property => property.Name.Value);
        Assert.Equal(["B", "D"], names);
    }

    [Fact]
    public void MemberOnTheLineOfAnUnclosedParameterList_IsKept()
    {
        var unit = ParseWithOneError("class C { func F(a: Int { } func G() { } }", "SILK1001", "Expected ')', got '{'", "{", 24);

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            abandoned => Assert.IsType<ErrorNode>(abandoned),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("var X: Int\n    get() = 1", "5\n    set(v) { }")]
    [InlineData("var X: Int get() { return 1 }", "5")]
    [InlineData("private var X: Int = 1\n    private set", "5")]
    public void UnexpectedTextAfterAnAccessor_IsOneErrorNodeWithTheProperty(string property, string text)
    {
        var declaration = $"{property} {text}";
        var topLevelMessage = $"Unexpected '{text[0]}'";

        var topLevel = ParseWithOneError($"{declaration}\nfunc G() {{ }}", "SILK1002", topLevelMessage, text);
        var member = ParseWithOneError($"class C {{\n{declaration}\nfunc G() {{ }} }}", "SILK1014", "Expected member declaration", text);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
        {
            Assert.Equal(2, nodes.Length);
            var error = Assert.IsType<ErrorNode>(nodes[0]);
            Assert.Equal(declaration.Length, error.Span.Length);
            Assert.Equal("X", error.Declaration?.Name?.Value);
            Assert.IsType<FunctionDeclaration>(nodes[1]);
        }
    }

    [Theory]
    [InlineData("let X: Int", "1")]
    [InlineData("let X", "Int = 1")]
    [InlineData("var X: Int = 1", "2 +\n3")]
    [InlineData("var X: Int", "{ return 1 }")]
    [InlineData("func X(a: Int)", "Int = a")]
    [InlineData("public func X(\na: Int\n)", "-> Int {\nreturn 1\n}")]
    [InlineData("func X(): Int = 1", "2")]
    [InlineData("interface X", "extends B { func F() { } }")]
    [InlineData("object X", "extends B { func F() { } }")]
    public void UnexpectedTextAfterADeclarationWithoutABody_IsOneErrorNodeWithIt(string declaration, string text)
    {
        var abandoned = $"{declaration} {text}";
        var name = text.Split(' ', '\n')[0].TrimEnd('>');

        var topLevel = ParseWithOneError($"{abandoned}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{name}'", text, declaration.Length + 1);
        var member = ParseWithOneError(
            $"class C {{\n{abandoned}\nfunc G() {{ }} }}", "SILK1014", "Expected member declaration", text, "class C {\n".Length + declaration.Length + 1);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
        {
            Assert.Equal(2, nodes.Length);
            var error = Assert.IsType<ErrorNode>(nodes[0]);
            Assert.Equal(abandoned.Length, error.Span.Length);
            Assert.Equal("X", error.Declaration?.Name?.Value);
            Assert.IsType<FunctionDeclaration>(nodes[1]);
        }
    }

    [Theory]
    [InlineData("var X: Int get() = 1\nfoo")]
    [InlineData("var X: Int = 1\nfoo")]
    [InlineData("func X(): Int = 1\nfoo")]
    [InlineData("func X() { } foo")]
    [InlineData("init() { } foo")]
    public void UnexpectedTextOnALaterLineOrAfterABody_LeavesTheMemberBound(string members)
    {
        var unit = ParseWithOneError($"class C {{\n{members}\n}}", "SILK1014", "Expected member declaration", "foo");

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            member => Assert.IsNotType<ErrorNode>(member),
            error => Assert.IsType<ErrorNode>(error));
    }

    [Theory]
    [InlineData("(")]
    [InlineData("{")]
    [InlineData("@A(")]
    public void ManyUnclosedBracketsAfterAProperty_TakeLinearTime(string bracket)
    {
        // If each looked for its end through all those after it, they would take minutes.
        var source = "var X: Int\n" + string.Concat(Enumerable.Repeat(bracket, 100_000));
        var time = System.Diagnostics.Stopwatch.StartNew();

        var unit = Parse(source);

        Assert.True(Assert.IsType<PropertyDeclaration>(unit.Declarations[0]).HasUnknownAccessors);
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Theory]
    [InlineData("static get() = 1", true)]
    [InlineData("foo", true)]
    [InlineData("private Y: Int", false)]
    [InlineData("init(x) { }", false)]
    public void BrokenLineAfterAProperty_LeavesItsAccessorsUnknown_UnlessItIsADeclaration(string line, bool isUnknown)
    {
        var text = SourceText.From($"class C {{\nvar X: Int\n{line}\nvar Z: Int = 1\n}}");
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();

        Assert.Single(parser.Diagnostics);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            before => Assert.Equal(isUnknown, Assert.IsType<PropertyDeclaration>(before).HasUnknownAccessors),
            broken => Assert.Equal(line.Length, Assert.IsType<ErrorNode>(broken).Span.Length),
            after => Assert.False(Assert.IsType<PropertyDeclaration>(after).HasUnknownAccessors));
    }

    [Theory]
    [InlineData("let private X: Int = 1", "property", "private", "X")]
    [InlineData("func override X() { }", "function", "override", "X")]
    public void KeywordBeforeAName_IsOneError_AndStartsNoDeclaration(string declaration, string kind, string keyword, string name)
    {
        var at = declaration.IndexOf(keyword, declaration.IndexOfAny([' ', '(']), StringComparison.Ordinal);

        var topLevel = ParseWithOneError($"{declaration}\nvar P: Int = 1", "SILK1007", $"Expected {kind} name", keyword, at);
        var member = ParseWithOneError(
            $"class C {{\n{declaration}\nvar P: Int = 1\n}}", "SILK1007", $"Expected {kind} name", keyword, "class C {\n".Length + at);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
        {
            Assert.Equal(2, nodes.Length);
            var error = Assert.IsType<ErrorNode>(nodes[0]);
            Assert.Equal(declaration.Length, error.Span.Length);
            Assert.Equal(name, error.Declaration?.Name?.Value);
            Assert.IsType<PropertyDeclaration>(nodes[1]);
        }
    }

    [Theory]
    [InlineData("let ", "var X: Int = 1", "SILK1007", "Expected property name")]
    [InlineData("let ", "private var X: Int = 1", "SILK1007", "Expected property name")]
    [InlineData("func foo ", "func X() { let y = }", "SILK1001", "Expected '(', got 'func'")]
    [InlineData("let A: ", "class X { func F( }", "SILK1003", "Expected type, got 'class'")]
    [InlineData("func F(", "func X() { }", "SILK1007", "Expected parameter name")]
    public void DeclarationAtTheErrorOnTheLineOfABrokenOne_IsAbandonedToo_AndDeclaresItsName(string broken, string declaration, string id, string message)
    {
        var at = declaration.Split(' ')[0];

        var topLevel = ParseWithOneError($"{broken}{declaration}\nvar P: Int = 1", id, message, at, broken.Length);
        var member = ParseWithOneError($"class C {{\n{broken}{declaration}\nvar P: Int = 1\n}}", id, message, at, "class C {\n".Length + broken.Length);

        foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
        {
            Assert.Collection(nodes,
                first => Assert.Equal(broken.TrimEnd().Length, Assert.IsType<ErrorNode>(first).Span.Length),
                second =>
                {
                    var error = Assert.IsType<ErrorNode>(second);
                    Assert.Equal(declaration.Length, error.Span.Length);
                    Assert.Equal("X", error.Declaration?.Name?.Value);
                },
                next => Assert.IsType<PropertyDeclaration>(next));
        }
    }

    [Fact]
    public void DeclarationWithoutItsKeyword_EndsTheBrokenOneBeforeIt()
    {
        const string Declarations = "public Int A = 1\npublic List<Int> B() { let x = 1 }\nprivate Int C; private Int D\npublic static override Int E\nfunc F() { }";
        Assert.Equal(["A", "B", "C", "D", "E"], NamesIn(Declarations, static unit => unit.Declarations, DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers));
        Assert.Equal(["A", "B", "C", "D", "E"], NamesIn(
            $"class X {{\n{Declarations}\n}}",
            static unit => Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            DiagnosticDescriptors.Parser.ExpectedMemberDeclaration));

        static IEnumerable<object?> NamesIn(string source, Func<CompilationUnit, ImmutableArray<SyntaxNode>> nodesOf, DiagnosticDescriptor expected)
        {
            var text = SourceText.From(source);
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
            var unit = parser.Parse();
            TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
            Assert.All(parser.Diagnostics, diagnostic => Assert.Same(expected, diagnostic.Descriptor));

            // Each is reported once, after its modifiers.
            Assert.Equal(["Int", "List", "Int", "Int", "static"], parser.Diagnostics.Select(diagnostic => text.GetText(diagnostic.Span)));

            var nodes = nodesOf(unit);
            Assert.IsType<FunctionDeclaration>(nodes[^1]);
            return nodes[..^1].Select(static node => Assert.IsType<ErrorNode>(node).Declaration?.Names[^1].Token.Value);
        }
    }

    [Theory]
    [InlineData("private X: Int = 1", false)]
    [InlineData("private X = 1", false)]
    [InlineData("private X { get; set; }", false)]
    [InlineData("private X(a: Int) { let y = }", true)]
    [InlineData("private X<T>(a: T): T = a", true)]
    public void ModifierAndNameWithoutAKeyword_IsOneBrokenDeclaration(string declaration, bool isFunction)
    {
        // One is broken itself, so that skipping it must stop at the next one.
        var source = $"private Y: Int = 1\n{declaration}\nfunc F() {{ }}";

        foreach (var (text, nodesOf) in new (string, Func<CompilationUnit, ImmutableArray<SyntaxNode>>)[]
        {
            (source, static unit => unit.Declarations),
            ($"class A {{\n{source}\n}}", static unit => Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members),
        })
        {
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(text)));
            var nodes = nodesOf(parser.Parse());

            Assert.Equal(["Y", "X"], parser.Diagnostics.Select(diagnostic => text.Substring(diagnostic.Span.Start, diagnostic.Span.Length)));
            Assert.Equal(3, nodes.Length);
            var error = Assert.IsType<ErrorNode>(nodes[1]);
            Assert.Equal(declaration, text.Substring(error.Span.Start, error.Span.Length));
            Assert.Equal((isFunction ? TokenKind.FuncKeyword : TokenKind.VarKeyword, "X"), (error.Declaration?.Keyword, error.Declaration?.Name?.Value));
            Assert.IsType<FunctionDeclaration>(nodes[2]);
        }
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

    [Theory]
    [InlineData("static ")]
    [InlineData("static private ")]
    [InlineData("static private Int X; ")]
    [InlineData("static private Int X\n")]
    [InlineData("a<\n")]
    [InlineData("infix a<\n")]
    [InlineData("private a b<\n")]
    [InlineData("private a<\n")]
    [InlineData("private a: ")]
    [InlineData("private a: Int\n")]
    [InlineData("private a(")]
    [InlineData("a;")]
    public void ManyNamesInARow_TakeLinearTime(string names)
    {
        // The first line is broken, so that all the others are skipped. If each looked through all those after
        // it, they would take a minute.
        var source = "private static Int F )\n" + string.Concat(Enumerable.Repeat(names, 100_000)) + "\nfunc F() { }";
        var time = System.Diagnostics.Stopwatch.StartNew();

        var unit = Parse(source);

        Assert.All(unit.Declarations.OfType<ErrorNode>(), static node => _ = node.Declaration);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[^1]);
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

    [Fact]
    public void BodyOfALocalTypeAfterAStrayTokenAndAnotherKeyword_BelongsToTheType()
        => ParseWithOneError("func Main() {\nlet * class T\n{\nNope()\n)\n}\n}", "SILK1007", "Expected property name", "*");

    [Theory]
    [InlineData("let ", "$ ")]
    [InlineData("let ", "(")]
    [InlineData("let ", "() ")]
    [InlineData("let ", "< ")]
    [InlineData("let ", "\"${")]
    [InlineData("let X", ", Y")]
    [InlineData("let X", ", Y<")]
    [InlineData("let X", ", (")]
    [InlineData("let X", " $ Y")]
    [InlineData("let X = 1", " < a,")]
    [InlineData("let X = 1", " < a, a: ")]
    [InlineData("let X", " 1")]
    [InlineData("func ", "(a) ")]
    [InlineData("func ", "(")]
    [InlineData("class ", "<")]
    public void ManyStrayTokensOrNamesInAList_TakeLinearTime(string start, string tokens)
    {
        // Looking for the end of the line, or for that of the brackets, again at each one takes minutes.
        var source = $"class C {{\n{start}{string.Concat(Enumerable.Repeat(tokens, 100_000))}\nfunc F() {{ }}\n}}";
        var time = System.Diagnostics.Stopwatch.StartNew();

        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        foreach (var node in parser.Parse().Declarations)
        {
            if (node is ClassDeclaration type)
                Assert.All(type.Members.OfType<ErrorNode>(), static member => _ = member.Declaration);
        }

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), $"It took {time.Elapsed}.");
    }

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
    [InlineData("let A: Int", "init() { }")]
    [InlineData("func A(): Int", "subscript { }")]
    public void InitOrSubscriptAfterATopLevelDeclaration_IsUnexpectedText(string declaration, string text)
    {
        var name = text.Split(' ', '(')[0];

        var unit = ParseWithOneError($"{declaration} {text}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{name}'", text);

        Assert.Collection(unit.Declarations,
            abandoned => Assert.Equal("A", Assert.IsType<ErrorNode>(abandoned).Declaration?.Name?.Value),
            next => Assert.IsType<FunctionDeclaration>(next));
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
    [InlineData("init(s: String): init(1) { }\nconvenience", " init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String)", "\ninit(x: Int) { }", "Expected '{', got 'init'")]
    [InlineData("init(s: String)", "\nprivate init(x: Int) { }", "Expected '{', got 'private'")]
    [InlineData("init(s: String): init(1);", " init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String): init(1);", " private init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String): init(1) { }", " init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("init(s: String): init(1) { }", " private init(x: Int) { }", "Expected 'self' or 'super', got 'init'")]
    [InlineData("func X 5:", " init(x: Int) { }", "Expected '(', got '5'")]
    [InlineData("let init =", " init(x: Int) { }", "Expected property name")]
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
    [InlineData("class C", "public B(n: Int) init(x: Int) { }", 1)]
    [InlineData("class C", "public C(n: Int) init(x: Int) { }", 0)]
    [InlineData("struct C", "public C(n: Int) init(x: Int) { }", 0)]
    [InlineData("class C", "class B { }\npublic C(n: Int) init(x: Int) { }", 0)]
    [InlineData("class C", "class B { let X = object { } }\npublic B(n: Int) init(x: Int) { }", 1)]
    [InlineData("class C", "public B(n: Int): private\ninit(x: Int) { }", 1)]
    public void InitOnTheLineOfABrokenFunction_BelongsToItWhenItIsNamedLikeItsType(string type, string members, int constructors)
    {
        var unit = Parse($"{type} {{\n{members}\n}}");

        var body = Assert.IsAssignableFrom<TypeDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Equal(constructors, body.OfType<ConstructorDeclaration>().Count());
        Assert.Single(body.OfType<ErrorNode>());
    }

    [Theory]
    [InlineData("func X() a.class B")]
    [InlineData("func X() a.let Z")]
    [InlineData("func X() self.func(1)")]
    [InlineData("func X() a?.enum E { }")]
    [InlineData("func X() a.open(1)")]
    [InlineData("func X() a.private let Z")]
    [InlineData("func X() a?.public final class B { }")]
    [InlineData("func X() a.infix func F( { }")]
    public void KeywordAfterADotAfterATopLevelDeclaration_StartsNoDeclaration(string abandoned)
    {
        var text = abandoned["func X() ".Length..];

        var unit = ParseWithOneError(
            $"{abandoned}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{text[..text.IndexOfAny(['.', '?'])]}'", text);

        Assert.Collection(unit.Declarations,
            error => Assert.Equal("X", Assert.IsType<ErrorNode>(error).Declaration?.Name?.Value),
            next => Assert.IsType<FunctionDeclaration>(next));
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
    [InlineData("(")]
    [InlineData("[")]
    [InlineData("?[")]
    [InlineData(".")]
    [InlineData("?.")]
    [InlineData("( .", "(")]
    [InlineData("[ (", "[")]
    [InlineData("5 (", "5")]
    public void DeclarationAfterAStrayOpenBracketOrDot_IsKept(string stray, string? first = null)
    {
        foreach (var declaration in new[] { "let X: Int = (1)", "private var X: Int", "func X(a: Int) { }", "class X(let Y: Int) { }" })
        {
            var topLevel = ParseWithOneError($"{stray} {declaration}\nfunc G() {{ }}", "SILK1002", $"Unexpected '{first ?? stray}'", stray);
            var member = ParseWithOneError($"class C {{\n{stray} {declaration}\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", stray);

            foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
            {
                Assert.Collection(nodes,
                    error => Assert.IsType<ErrorNode>(error),
                    kept => Assert.IsNotType<ErrorNode>(kept),
                    next => Assert.IsType<FunctionDeclaration>(next));
            }
        }
    }

    [Theory]
    [InlineData("private (", "(")]
    [InlineData("private [", "[")]
    [InlineData("private ?[", "?[")]
    [InlineData("private .", ".")]
    [InlineData("private ?.", "?.")]
    [InlineData("public final (", "(")]
    [InlineData("private ( .", "(")]
    public void DeclarationAfterModifiersAndAStrayOpenBracketOrDot_IsAbandonedToo_AndDeclaresItsName(string text, string stray)
    {
        var at = text.IndexOf(stray, StringComparison.Ordinal);
        foreach (var declaration in new[] { "let X: Int = (1)", "private var X: Int", "func X(a: Int) {\n}", "class X(let Y: Int) { }" })
        {
            var topLevel = ParseWithOneError($"{text} {declaration}\nfunc G() {{ }}", "SILK1013", "Expected declaration after modifiers", stray, at);
            var member = ParseWithOneError(
                $"class C {{\n{text} {declaration}\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", stray, "class C {\n".Length + at);

            foreach (var nodes in new[] { topLevel.Declarations, Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations)).Members })
            {
                Assert.Collection(nodes,
                    node =>
                    {
                        var error = Assert.IsType<ErrorNode>(node);
                        Assert.Equal(text.Length + 1 + declaration.Length, error.Span.Length);
                        Assert.Equal("X", error.Declaration?.Name?.Value);
                    },
                    next => Assert.IsType<FunctionDeclaration>(next));
            }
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
    [InlineData("foo\n(")]
    [InlineData("foo\n.")]
    [InlineData("foo\n[ .")]
    [InlineData("foo(1)\n(")]
    [InlineData("[A,\n")]
    public void DeclarationAfterAStrayTokenOnTheLineAfterBrokenText_IsKept(string text)
    {
        var unit = ParseWithOneError($"class C {{\n{text} let X: Int = (1)\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", text.TrimEnd());

        Assert.Collection(Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members,
            error => Assert.IsType<ErrorNode>(error),
            kept => Assert.IsType<PropertyDeclaration>(kept),
            next => Assert.IsType<FunctionDeclaration>(next));
    }

    [Theory]
    [InlineData("(")]
    [InlineData(".")]
    public void MemberAfterAStrayTokenOnTheLineOfAnother_IsKept(string stray)
    {
        var unit = ParseWithOneError(
            $"class C {{\nfunc F() {{ }} {stray} let X: Int = 1\nfunc G() {{ }}\n}}", "SILK1014", "Expected member declaration", stray, "class C {\nfunc F() { } ".Length);

        Assert.Equal(
            [typeof(FunctionDeclaration), typeof(ErrorNode), typeof(PropertyDeclaration), typeof(FunctionDeclaration)],
            Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members.Select(static member => member.GetType()));
    }

    [Theory]
    [InlineData(")", "SILK1002", "Unexpected ')'")]
    [InlineData("]", "SILK1002", "Unexpected ']'")]
    [InlineData("@", "SILK1002", "Unexpected '@'")]
    [InlineData("$", "SILK0001", "Invalid character '$'")]
    [InlineData("#", "SILK0001", "Invalid character '#'")]
    [InlineData("?.", "SILK1002", "Unexpected '?.'")]
    public void LocalDeclarationAfterAStrayToken_IsKept(string stray, string id, string message)
    {
        foreach (var (declaration, type) in new[]
        {
            ("let x = 1", typeof(LocalDeclarationStatement)),
            ("private var x: Int", typeof(LocalDeclarationStatement)),
            ("func F() { }", typeof(DeclarationStatement)),
            ("class A { }", typeof(DeclarationStatement)),
        })
        {
            var text = SourceText.From($"func Main() {{\n{stray} {declaration}\nPrint(1)\n}}");
            var lexer = new Silk.Compiler.Lexer.Lexer(text);
            var parser = new Silk.Compiler.Syntax.Parser(lexer);
            var unit = parser.Parse();

            var only = Assert.Single(parser.Diagnostics);
            Assert.Equal((id, message, new TextSpan(14, stray.Length)), (only.Descriptor.Id, only.Message, only.Span));
            TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
            var statements = BodyOf(Assert.Single(unit.Declarations)).Statements;
            Assert.Equal([typeof(ExpressionStatement), type, typeof(ExpressionStatement)], statements.Select(static statement => statement.GetType()));
            Assert.Equal(only.Span, Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(statements[0]).Expression).Span);
        }
    }

    [Theory]
    [InlineData("let a = 1 )", 2)] // The text may be the rest of the local before it, which is abandoned too.
    [InlineData("Print(1) )", 3)]
    public void LocalAfterAStrayTokenOnTheLineOfAStatement_IsKept(string text, int count)
    {
        var unit = ParseWithOneError(
            $"func Main() {{\n{text} let x = 1\n}}", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline", ")", 13 + text.Length);

        var statements = BodyOf(Assert.Single(unit.Declarations)).Statements;
        Assert.Equal(count, statements.Length);
        Assert.IsType<LocalDeclarationStatement>(statements[^1]);
    }

    [Theory]
    [InlineData("class A ) let x = 1\n{ }")]
    [InlineData("interface I ) let x: Int\n{\n}")]
    [InlineData("func F(a: Int)) let b: Int) { }")]
    [InlineData("class A ) let N: Int) { }")]
    public void LocalAfterAStrayTokenOnTheLineOfAHeader_BelongsToIt(string text)
    {
        var source = $"func Main() {{\n{text}\n}}";

        var unit = ParseWithOneError(
            source, "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline",
            ")", source.IndexOf(") let", StringComparison.Ordinal));

        AssertAbandoned(Assert.Single(BodyOf(Assert.Single(unit.Declarations)).Statements), source, text);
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
    /// The <c>}</c> of a statement without its <c>{</c> is counted once, although it is read twice: also while
    /// the parser looks for the end of the bracket.
    /// </summary>
    [Theory]
    [InlineData("( ")]
    [InlineData("(\n")]
    [InlineData("[ ")]
    [InlineData(". ")]
    [InlineData("@ ")]
    public void MissingOpenBraceInAMemberAfterAStrayToken_LeavesTheMemberOpen(string stray)
    {
        const string body = "() {\n        if a Print(1) }\n        let b = 1\n    }\n";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(
            SourceText.From($"class C {{\n    {stray}func F{body}    {stray}func G{body}    func H() {{ }}\n}}\nfunc Main() {{ }}")));

        var unit = parser.Parse();

        Assert.Equal(4, parser.Diagnostics.Count());
        Assert.Equal(2, unit.Declarations.Length);
        Assert.Equal(
            [typeof(ErrorNode), typeof(FunctionDeclaration), typeof(ErrorNode), typeof(FunctionDeclaration), typeof(FunctionDeclaration)],
            Assert.IsType<ClassDeclaration>(unit.Declarations[0]).Members.Select(static member => member.GetType()));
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
    [InlineData("( let X: Int = 1; ( func F() { }")]
    [InlineData("( let X: Int = 1; func F() { }")]
    [InlineData("( let X: Int = 1; . func F() { }")]
    public void StrayOpenBracketBeforeAMember_EndsAtTheNextOneOnItsLine(string members)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"class C {{ {members} }}")));

        var unit = parser.Parse();

        Assert.Equal(
            [typeof(PropertyDeclaration), typeof(FunctionDeclaration)],
            Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members
                .Where(static member => member is not ErrorNode).Select(static member => member.GetType()));
        Assert.Equal(members.Count(static c => c is '(' or '.') - 1, parser.Diagnostics.Count());
    }

    [Fact]
    public void StrayOpenBracketBeforeAMember_IsNotClosedInALaterOne()
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(
            SourceText.From("class C {\n( var X: Int = 0\nfunc F() { }\nfunc G() { } )\n}")));

        var unit = parser.Parse();

        Assert.Equal(2, parser.Diagnostics.Count());
        Assert.Equal(
            [typeof(ErrorNode), typeof(PropertyDeclaration), typeof(FunctionDeclaration), typeof(FunctionDeclaration), typeof(ErrorNode)],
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
    // line would name with it (rule 5.5.8).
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
