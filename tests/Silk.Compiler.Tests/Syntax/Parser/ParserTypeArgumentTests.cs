using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Type arguments in expressions, and the comparisons that look like them.
/// </summary>
public sealed class ParserTypeArgumentTests
{
    /// <summary>
    /// Parses <paramref name="expression"/> and returns the text of each list of type arguments
    /// of a name in it, but not of those inside another.
    /// </summary>
    private static List<string> TypeArgumentsIn(string expression)
    {
        var parsed = ParseExpression(expression, out var diagnostics);
        Assert.Empty(diagnostics);
        return [.. Find(parsed).Select(list => expression[list.Span.Start..list.Span.End])];

        static IEnumerable<TypeArgumentList> Find(SyntaxNode node)
            => node.Children.SelectMany(child => child is TypeArgumentList list ? [list] : Find(child));
    }

    [Theory]
    [InlineData("List<Int>()", "<Int>")]
    [InlineData("Map<String, Int>(1)", "<String, Int>")]
    [InlineData("Box<Box<Int>>(1)", "<Box<Int>>")]
    [InlineData("Box<Int?>(1)", "<Int?>")]
    [InlineData("Box<System.Text.Rune>(1)", "<System.Text.Rune>")]
    [InlineData("Box<Outer<Int>.Inner>(1)", "<Outer<Int>.Inner>")]
    [InlineData("Box<(Int, String) -> Bool>(1)", "<(Int, String) -> Bool>")]
    [InlineData("Box<() -> Box<Int>>(1)", "<() -> Box<Int>>")]
    [InlineData("Box<((Int) -> Bool)?>(1)", "<((Int) -> Bool)?>")]
    [InlineData("Box<Int.(Int) -> Bool>(1)", "<Int.(Int) -> Bool>")]
    [InlineData("Box<Int?.() -> Bool>(1)", "<Int?.() -> Bool>")]
    [InlineData("Box<List<Int>.() -> Bool>(1)", "<List<Int>.() -> Bool>")]
    [InlineData("Box<(Int) -> Int?>(1)", "<(Int) -> Int?>")]
    [InlineData("Box< Int , String >(1)", "< Int , String >")]
    [InlineData("Box<\n    Int,\n    String\n>(1)", "<\n    Int,\n    String\n>")]
    [InlineData("EqualityComparer<Int>.Default", "<Int>")]
    [InlineData("a.b.List<Int>()", "<Int>")]
    [InlineData("a?.Get<Int>()", "<Int>")]
    [InlineData("a.List<Int>.Empty", "<Int>")]
    [InlineData("a.class<Int>()", "<Int>")]
    [InlineData("extension<Int>(2)", "<Int>")]
    [InlineData("P(a<b, c>(d))", "<b, c>")]
    [InlineData("1 + F<Int>(2) < 3", "<Int>")]
    [InlineData("\"${Box<Int>(1).Value}\"", "<Int>")]
    [InlineData("if F<Int>(1) { }", "<Int>")]
    public void TypeArguments_FollowAName(string expression, string expected)
        => Assert.Equal([expected], TypeArgumentsIn(expression));

    [Theory]
    [InlineData("a < b")]
    [InlineData("a<b")]
    [InlineData("a.b<c")]
    [InlineData("a<b && c>(d)")]
    [InlineData("P(a < b, c > (d))")]
    [InlineData("P(a<b, c> (d))")]
    [InlineData("P(a <b, c>(d))")]
    [InlineData("P(a<b, c>d)")]
    [InlineData("P(a<b, c>-d)")]
    [InlineData("P(a<1, c>(d))")]
    [InlineData("P(a<b + 1, c>(d))")]
    [InlineData("P(f()<b, c>(d))")]
    [InlineData("if a<b { }")]
    [InlineData("if a < b { }")]
    public void AnyOtherLessThan_IsAComparison(string expression)
        => Assert.Empty(TypeArgumentsIn(expression));

    [Theory]
    [InlineData("Apply<Int> { it }")]
    [InlineData("a.Apply<Int> { it }")]
    [InlineData("Apply<Int>{ it }")]
    [InlineData("Apply<Int>() { it }")]
    public void TrailingLambda_MayFollowTypeArguments(string expression)
    {
        Assert.Equal(["<Int>"], TypeArgumentsIn(expression));

        var call = Assert.IsType<CallExpression>(ParseExpression(expression, out _));
        Assert.NotNull(call.TrailingLambda);
    }

    [Theory]
    [InlineData("List<>()", "Expected expression, got '>'")]
    [InlineData("List<Int,>()", "Expected ';' or a newline, got ','")]
    [InlineData("List<(Int, Int)>()", "Expected ')', got ','")]
    [InlineData("List<Int.() >()", "Expected member name, got '('")]
    [InlineData("List<()>(1)", "Expected expression, got ')'")]
    [InlineData("List<Int.(Int)>(1)", "Expected member name, got '('")]
    [InlineData("List<A.B.() -> Int>(1)", "Expected member name, got '('")]
    [InlineData("List<(Int) -> Int??>(1)", "Expected ';' or a newline, got '-'")]
    [InlineData("List<Int ?>(1)", "Expected an expression after '?' in a ternary, got '>'")]
    [InlineData("List<Int ?.() -> Bool>(1)", "Expected member name, got '('")]
    [InlineData("n<Int>...5", "Expected expression, got '.'")]
    [InlineData("n<Int>..<5", "Expected expression, got '.'")]
    [InlineData("n<Int>", "Expected expression, got '}'")]
    public void AnythingElse_IsASyntaxErrorOfAComparison(string statement, string message)
    {
        ParseBlock(statement, out var diagnostics);

        Assert.Equal(message, Assert.Single(diagnostics).Message);
    }

    [Fact]
    public void DotAfterASpace_StartsAMemberOfTheExpectedType()
    {
        // A '>' that no '.' touches ends no type arguments, so it compares.
        var comparison = Assert.IsType<BinaryExpression>(ParseExpression("List<Int> .Foo()", out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal(BinaryOperatorKind.GreaterThan, comparison.Operator.Kind);
        Assert.IsType<ImplicitMemberExpression>(Assert.IsType<CallExpression>(comparison.Right).Callee);
    }

    [Fact]
    public void BraceAfterACondition_StartsTheBody()
        => Assert.Empty(TypeArgumentsIn("if a<b> { 1 } { }"));

    [Fact]
    public void Names_KeepTheirTypeArguments()
    {
        const string source = "a.Get<Int, String>";
        var call = Assert.IsType<CallExpression>(ParseExpression($"{source}(1)", out _));

        var member = Assert.IsType<MemberAccessExpression>(call.Callee);
        Assert.Equal("Get", member.Name);
        Assert.Equal(2, Assert.IsType<TypeArgumentList>(member.TypeArguments).Arguments.Count);
        Assert.Equal(TextSpan.FromBounds(0, source.Length), member.Span);
        Assert.Null(Assert.IsType<IdentifierExpression>(member.Target).TypeArguments);
    }

    [Fact]
    public void TypeArguments_OwnTheirTokensAndPrintAsTheyAreWritten()
    {
        var source = SourceText.From("func Main() { List<Int>(a.Get<Int, String>()) }");
        var unit = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source)).Parse();

        TokenOwnership.AssertEveryTokenHasOneOwner(source, unit);
        Assert.Contains("List<Int>(a.Get<Int, String>())", Helpers.PrettyPrinter.Print(unit));
    }
}
