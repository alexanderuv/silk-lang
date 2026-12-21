using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// In a well-formed syntax tree every token belongs to exactly one node: separators and
/// both tokens of <c>-&gt;</c> are held by the node they belong to, and a lambda's braces
/// by the lambda alone.
/// </summary>
public sealed class ParserTokenOwnershipTests
{
    [Fact]
    public void Block_HoldsTheSemicolonsAfterItsStatements()
    {
        const string source = "func F() { let a = 1; let b = 2;\n F() }";

        var block = Single<Block>(source);

        Assert.Equal(OffsetsOf(source, ';'), block.Semicolons.Select(token => token.Span.Start));
        Assert.Equal(3, block.Statements.Length);
    }

    [Fact]
    public void WhenEntry_HoldsBothTokensOfItsArrow()
    {
        const string source = "func F() { when x { 1 -> a\n else -> b } }";

        var entries = Single<WhenExpression>(source).Entries;

        Assert.All(entries, entry => AssertArrow(source, entry.ArrowTokens));
        Assert.Equal(source.LastIndexOf("->", StringComparison.Ordinal), entries[1].ArrowTokens[0].Span.Start);
    }

    [Fact]
    public void WhenEntry_HoldsTheCommasBetweenItsConditions()
    {
        const string source = "func F() { when x { 1, 2, 3 -> a } }";

        var conditions = Assert.Single(Single<WhenExpression>(source).Entries).Conditions;

        Assert.Equal(3, conditions.Count);
        Assert.Equal(OffsetsOf(source, ','), conditions.Separators.Select(token => token.Span.Start));
    }

    [Fact]
    public void WhenExpression_HoldsTheSemicolonsAfterItsEntries()
    {
        const string source = "func F() { when x { 1 -> a; 2 -> b; else -> c } }";

        var when = Single<WhenExpression>(source);

        Assert.Equal(3, when.Entries.Length);
        Assert.Equal(OffsetsOf(source, ';'), when.Semicolons.Select(token => token.Span.Start));
    }

    [Fact]
    public void FunctionType_HoldsBothTokensOfItsArrow()
    {
        const string source = "func F(f: (Int) -> Int, g: Int.() -> Int, h: String?.() -> Int) { }";

        var types = Descendants(Parse(source)).OfType<FunctionTypeSyntax>().ToList();

        Assert.Equal(3, types.Count);
        Assert.All(types, type => AssertArrow(source, type.ArrowTokens));
    }

    [Fact]
    public void Lambda_HoldsBothTokensOfItsArrow()
    {
        const string source = "func F() { let f = { -> 1 } }";

        AssertArrow(source, Single<LambdaExpression>(source).ArrowTokens);
    }

    [Fact]
    public void Lambda_WithoutParameters_HoldsNoArrow()
    {
        Assert.Empty(Single<LambdaExpression>("func F() { let f = { 1 } }").ArrowTokens);
    }

    [Fact]
    public void Lambda_HoldsTheCommasBetweenItsParameters()
    {
        const string source = "func F() { let f = { x, y: Int, z -> x } }";

        var parameters = Single<LambdaExpression>(source).Parameters;

        Assert.Equal(3, parameters.Count);
        Assert.Equal(OffsetsOf(source, ','), parameters.Separators.Select(token => token.Span.Start));
    }

    [Theory]
    [InlineData("func F() { let f = { } }")]
    [InlineData("func F() { let f = { 1 } }")]
    [InlineData("func F() { let f = { x -> x } }")]
    [InlineData("func F() { G() { x -> x } }")]
    public void Lambda_HoldsItsBracesAlone(string source)
    {
        var lambda = Single<LambdaExpression>(source);

        Assert.Equal(source.IndexOf('{', source.IndexOf('{') + 1), lambda.OpenBrace.Span.Start);
        Assert.Equal(source.LastIndexOf('}', source.LastIndexOf('}') - 1), lambda.CloseBrace.Span.Start);
    }

    [Fact]
    public void Lambda_HoldsItsStatementsAndTheSemicolonsAfterThem()
    {
        const string source = "func F() { let f = { x -> let y = x; y } }";

        var lambda = Single<LambdaExpression>(source);

        Assert.Equal(2, lambda.Statements.Length);
        Assert.Equal(OffsetsOf(source, ';'), lambda.Semicolons.Select(token => token.Span.Start));
    }

    [Fact]
    public void DestructuringFor_HoldsEachNameOnceAndTheCommasBetweenThem()
    {
        const string source = "func F() { for (a, b, c) in xs { } }";

        var loop = Single<ForStatement>(source);

        Assert.NotNull(loop.Destructuring);
        Assert.Equal(source.IndexOf('a'), loop.Variable.Span.Start);
        Assert.Equal(OffsetsOf(source, ','), loop.Destructuring.Commas.Select(token => token.Span.Start));
    }

    [Theory]
    [InlineData("{ 1 }")]
    [InlineData("{ x -> x }")]
    [InlineData("return")]
    [InlineData("{ return }")]
    [InlineData("if true { 1 } else { 2 }")]
    [InlineData("when (1) { 1 -> 2; else -> { 3 } }")]
    [InlineData("object { func f() { } }")]
    public void Interpolation_HoldsItsExpressionAndEndsAtItsOwnBrace(string expression)
    {
        var source = $"func F() {{ let s = \"a${{ {expression} }}b\" }}";

        var parts = Single<InterpolatedStringExpression>(source).Parts;

        Assert.Equal(3, parts.Length);
        var interpolation = Assert.IsType<InterpolatedStringInterpolation>(parts[1]);
        Assert.Equal(source.IndexOf("}b", StringComparison.Ordinal), interpolation.InterpolationEnd!.Value.Span.Start);
    }

    private static void AssertArrow(string source, ImmutableArray<Token> arrow)
    {
        Assert.Equal([TokenKind.Minus, TokenKind.GreaterThan], arrow.Select(token => token.Kind));
        Assert.Equal("->", source[arrow[0].Span.Start..arrow[1].Span.End]);
    }

    private static IEnumerable<int> OffsetsOf(string source, char character)
        => Enumerable.Range(0, source.Length).Where(offset => source[offset] == character);

    /// <summary>
    /// Parses <paramref name="source"/> as <see cref="Parse"/> does and returns its one node
    /// of type <typeparamref name="T"/>.
    /// </summary>
    private static T Single<T>(string source) where T : SyntaxNode
        => Assert.Single(Descendants(Parse(source)).OfType<T>());

    /// <summary>
    /// Parses <paramref name="source"/>, asserting it parses without diagnostics and that
    /// every token has exactly one owner.
    /// </summary>
    private static SyntaxNode Parse(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));

        var unit = parser.Parse();

        Assert.Empty(parser.Diagnostics);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node)
        => node.Children.SelectMany(Descendants).Prepend(node);
}
