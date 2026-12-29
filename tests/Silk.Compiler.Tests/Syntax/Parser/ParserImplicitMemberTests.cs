using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Members of the expected type, written with a leading dot: where one starts, and
/// which line of a <c>when</c> that starts with a dot is an entry of its own.
/// </summary>
public sealed class ParserImplicitMemberTests
{
    /// <summary>
    /// Parses <paramref name="entries"/>, each on a line of its own, as those of a <c>when</c>.
    /// </summary>
    private static WhenExpression ParseWhen(string entries)
        => Assert.IsType<WhenExpression>(Assert.IsType<ExpressionStatement>(ParseStatement($"when d {{\n{entries}\n}}")).Expression);

    [Fact]
    public void DotAndName_AreAnExpression()
    {
        var member = Assert.IsType<ImplicitMemberExpression>(ParseExpression(".Monday", out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal("Monday", member.Name);
        Assert.Equal((0, 7), (member.Span.Start, member.Span.End));
    }

    [Fact]
    public void Arguments_MakeItACall()
    {
        var call = Assert.IsType<CallExpression>(ParseExpression(".Parse(\"1.2\")", out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal("Parse", Assert.IsType<ImplicitMemberExpression>(call.Callee).Name);
        Assert.Single(call.Arguments);
    }

    [Theory]
    [InlineData("F(.A, b: .B)")]
    [InlineData("a == .A && .B != b")]
    [InlineData("c ? .A : .B")]
    [InlineData("0 ... .A")]
    [InlineData("a[.A]")]
    [InlineData("-.A")]
    [InlineData(".class")]
    [InlineData(".Get<Int>(1)")]
    [InlineData(".Create { 1 }")]
    public void Member_StandsWhereAnOperandDoes(string source)
    {
        ParseExpression(source, out var diagnostics);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData(".A.B", "B")]
    [InlineData(".A\n.B", "B")]
    public void SecondDot_IsAMemberOfTheFirst(string source, string name)
    {
        var member = Assert.IsType<MemberAccessExpression>(ParseExpression(source, out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal(name, member.Name);
        Assert.IsType<ImplicitMemberExpression>(member.Target);
    }

    [Theory]
    [InlineData("if d == .A { 1 }")]
    [InlineData("while d == .A { }")]
    [InlineData("when d == .A { else -> 1 }")]
    public void BraceAfterACondition_IsNoTrailingLambda(string source)
    {
        var condition = ParseStatement(source) switch
        {
            WhileStatement loop => loop.Condition,
            ExpressionStatement { Expression: IfExpression conditional } => conditional.Condition,
            ExpressionStatement { Expression: WhenExpression conditional } => conditional.Subject,
            _ => null,
        };

        Assert.IsType<ImplicitMemberExpression>(Assert.IsType<BinaryExpression>(condition).Right);
    }

    [Theory]
    [InlineData("let x = . 5", "Expected member name, got '5'")]
    [InlineData("let x = .", "Expected member name, got '}'")]
    [InlineData("let x = ...5", "Expected expression, got '.'")]
    [InlineData("let x = ..A", "Expected expression, got '.'")]
    public void DotWithoutAName_IsASyntaxError(string statement, string message)
    {
        ParseBlock(statement, out var diagnostics);

        Assert.Equal(message, Assert.Single(diagnostics).Message);
    }

    [Theory]
    [InlineData("return .A")]
    [InlineData("x = .A")]
    [InlineData("let x: T = .A")]
    [InlineData("let x: T =\n.A")]
    [InlineData("F();.A")]
    [InlineData("while c { }\n.A")]
    public void Member_MayStartAValueOrAStatement(string body)
    {
        ParseBlock(body, out var diagnostics);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("F()")]
    [InlineData("F() + 1")]
    [InlineData("x = 1")]
    [InlineData("x += F()")]
    [InlineData("return 1")]
    [InlineData("return")]
    [InlineData("throw e")]
    [InlineData("let x = 1")]
    [InlineData("break")]
    [InlineData("{ 1 }")]
    [InlineData("c ? 1 : 2")]
    [InlineData("if c { 1 } else { 2 }")]
    [InlineData("list.Map { it }")]
    [InlineData("x as Int")]
    [InlineData("x as System.Int32")]
    [InlineData("x is Int")]
    [InlineData(".C")]
    [InlineData("list\n        .First()\n        .Name")]
    [InlineData("\\String.Length")]
    [InlineData("let x: Foo")]
    [InlineData("let x: System\n        .Int32")]
    [InlineData("let x: List<Int>")]
    [InlineData("func F(): Foo")]
    [InlineData("func F(a: System\n        .Int32, f: (Int) -> Int) { }")]
    [InlineData("let x: Map<System\n        .Int32, (Int) -> Int>")]
    [InlineData("F({ x: System\n        .Int32 -> x })")]
    [InlineData("when e { else -> 1 }")]
    public void LineOfAWhenThatLeadsToAnArrow_StartsAnEntry(string body)
    {
        var entries = ParseWhen($"    .A -> {body}\n    .B -> 2\n    else -> 3").Entries;

        Assert.Equal(3, entries.Length);
        var condition = Assert.IsType<ExpressionWhenCondition>(Assert.Single(entries[1].Conditions));
        Assert.Equal("B", Assert.IsType<ImplicitMemberExpression>(condition.Expression).Name);
    }

    [Theory]
    [InlineData("if c { F(1 }")]
    [InlineData("if c { a[1 }")]
    [InlineData("if c { F(1)) }")]
    [InlineData("if c { a[1]] }")]
    [InlineData("while c { F((1) }")]
    [InlineData("F({ G(1)) })")]
    [InlineData("F({ G(1 })")]
    public void UnbalancedBracketInTheBracesOfABody_HidesNoEntry(string body)
    {
        // The error in the next entry shows that it was parsed as one.
        Assert.Contains("Expected ')', got '2'", ErrorsWith(".B"));
        Assert.Equal(ErrorsWith("T.B"), ErrorsWith(".B"));

        IEnumerable<string> ErrorsWith(string condition)
        {
            ParseBlock($"when d {{\n    .A -> {body}\n    {condition} -> F(2 2)\n    else -> 3\n}}", out var diagnostics);
            return diagnostics.Select(static diagnostic => diagnostic.Message);
        }
    }

    [Theory]
    [InlineData(".Foo([) -> 2", "Expected expression, got '['")]
    [InlineData(".Foo(1 -> 2", "Expected ')', got '-'")]
    [InlineData(".Foo[1 -> 2", "Expected ']', got '-'")]
    [InlineData(".Foo(]) -> 2", "Expected expression, got ']'")]
    public void UnbalancedBracketInAnEntryWithALeadingDot_IsReportedWhereItIs(string entry, string message)
    {
        ParseBlock($"when d {{\n    1 -> y is T\n    {entry}\n}}", out var diagnostics);

        Assert.Equal(message, Assert.Single(diagnostics).Message);
    }

    [Theory]
    [InlineData(".B, .C -> 2", 2)]
    [InlineData(".B,\n    .C -> 2", 2)]
    [InlineData(".B, in 1...2, is Foo -> 2", 3)]
    [InlineData(".B\n    -> 2", 1)]
    [InlineData(".B -> 2; else -> 3", 1)]
    [InlineData(".Parse(\"1\") -> 2", 1)]
    [InlineData(".Parse(\n        \"${F({ x -> x })}\") -> 2", 1)]
    [InlineData(".Find { x -> x } -> 2", 1)]
    [InlineData(".Get<Int>(1) -> 2", 1)]
    [InlineData(".Get<(Int) -> Int>(1) -> 2", 1)]
    public void EntryThatStartsWithADot_MayHaveMoreConditionsAndArguments(string entry, int conditions)
    {
        var entries = ParseWhen($"    1 -> F()\n    {entry}").Entries;

        Assert.IsType<CallExpression>(entries[0].Body);
        Assert.Equal(conditions, entries[1].Conditions.Count);
    }

    [Theory]
    [InlineData(".First()")]
    [InlineData(".Map { x -> x }")]
    [InlineData(".Map { x -> x }\n        .First()")]
    [InlineData(".Map({ x -> x })")]
    [InlineData(".Map<(Int) -> Int>(1)")]
    [InlineData("?.First()")]
    [InlineData(".Name\n    5 -> 2")]
    [InlineData(".Name; 5 -> 2")]
    public void AnyOtherLineThatStartsWithADot_ContinuesTheBody(string line)
    {
        var body = ParseWhen($"    1 -> list\n        {line}").Entries[0].Body;

        Assert.True(body is MemberAccessExpression or CallExpression, body.GetType().Name);
    }

    [Theory]
    [InlineData("let x = 5\n.Foo -> 3")]
    [InlineData("when d { else -> 1 }\n.Foo -> 3")]
    [InlineData("when d { else -> { F()\n.Foo -> 3 } }")]
    public void LineOutsideTheEntriesOfAWhen_ContinuesTheOneBeforeIt(string source)
    {
        ParseBlock(source, out var diagnostics);

        Assert.Equal("Expected ';' or a newline, got '-'", Assert.Single(diagnostics).Message);
    }

    [Fact]
    public void LineThatStartsWithADot_ContinuesACondition()
    {
        // No entry can start before the '->' of this one.
        var entry = Assert.Single(ParseWhen("    list\n        .First() -> 1").Entries);

        var condition = Assert.IsType<ExpressionWhenCondition>(Assert.Single(entry.Conditions));
        Assert.IsType<MemberAccessExpression>(Assert.IsType<CallExpression>(condition.Expression).Callee);
    }

    [Theory]
    [InlineData("is System\n        .Int32")]
    [InlineData("x as System\n        .Int32")]
    public void LineThatStartsWithADot_ContinuesTheTypeInACondition(string condition)
        => Assert.Single(ParseWhen($"    {condition} -> 1").Entries);

    [Fact]
    public void LineThatStartsWithADot_ContinuesTheTypeOfALambdaParameter()
    {
        ParseExpression("F({ x: System\n    .Int32 -> x })", out var diagnostics);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void NestedWhen_KeepsItsOwnEntries()
    {
        var outer = ParseWhen("""
                .A -> when e {
                    .X -> 1
                    .Y -> 2
                }
                .B -> 3
            """);

        Assert.Equal(2, outer.Entries.Length);
        Assert.Equal(2, Assert.IsType<WhenExpression>(outer.Entries[0].Body).Entries.Length);
    }

    [Theory]
    [InlineData(".Monday")]
    [InlineData(".Parse(\"1\")")]
    public void PrettyPrinter_WritesItAsItIs(string source)
        => Assert.Equal(source, Helpers.PrettyPrinter.Print(ParseExpression(source, out _)));
}
