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
/// A declaration's header continues over lines until its body opens or the declaration is
/// complete (rule 4.3.7).
/// </summary>
public sealed class ParserDeclarationHeaderTests
{
    private static CompilationUnit Parse(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        Assert.True(parser.Diagnostics.Count == 0, $"{source}\n{string.Join("\n", parser.Diagnostics)}");
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    private static List<Token> Tokenize(string source) => [.. new Silk.Compiler.Lexer.Lexer(SourceText.From(source)).Tokenize()];

    /// <summary>
    /// A line break before or after any of these tokens leaves the header's tree as it is.
    /// </summary>
    private static bool TakesLineBreaks(TokenKind kind) => kind is TokenKind.Colon or TokenKind.Comma
        or TokenKind.WhereKeyword or TokenKind.ByKeyword or TokenKind.Equals or TokenKind.OpenBrace;

    /// <summary>
    /// The nodes under <paramref name="node"/> with the tokens each one spans, numbered from
    /// the start of the source, so that two layouts of one source can be compared.
    /// </summary>
    private static string Describe(SyntaxNode node, List<Token> tokens)
    {
        var spanned = tokens.Index().Where(token => token.Item.Span.Start >= node.Span.Start && token.Item.Span.End <= node.Span.End).ToList();
        var children = node.Children.Select(child => Describe(child, tokens));
        return $"{node.GetType().Name}[{spanned[0].Index}..{spanned[^1].Index}]({string.Join(", ", children)})";
    }

    private static string DescribeDeclaration(string source)
        => Describe(Assert.Single(Parse(source).Declarations), Tokenize(source));

    [Theory]
    [InlineData("class C<T, U>(let a: T = 1, b: U) : A(1, 2), I by x, J by y.z, K where T : L & M, U : N { }")]
    [InlineData("class C : I by x")]
    [InlineData("struct S<T>(let a: T = 1, b: Int) : I, J<T> where T : K, U : L { }")]
    [InlineData("interface I<in T, U> : J, K<T> where T : L, U : M { }")]
    [InlineData("object O : A(1), I by x, J by F() { }")]
    [InlineData("extension Foo : I, J where T : K, U : L { }")]
    [InlineData("func F<T>(a: Int = 1, b: T): T where T : K, U : L { }")]
    [InlineData("func F<T>(a: Int = 1, b: T): T where T : K, U : L = a")]
    [InlineData("let P: Int = 1")]
    [InlineData("let P: Int by x")]
    public void Header_ContinuesOverLineBreaks(string header)
    {
        var expected = DescribeDeclaration(header);
        var expectedInBlock = DescribeDeclaration($"func F() {{ {header} }}");
        var positions = Tokenize(header)
            .Where(token => TakesLineBreaks(token.Kind))
            .SelectMany(token => new[] { token.Span.Start, token.Span.End })
            .ToList();

        foreach (var lineBreak in new[] { "\n", "\n\n  \n", " // comment\n\n/* comment */ " })
        {
            var layouts = positions.Select(position => header.Insert(position, lineBreak))
                .Append(positions.OrderDescending().Aggregate(header, (source, position) => source.Insert(position, lineBreak)));
            foreach (var layout in layouts)
            {
                Assert.Equal(expected, DescribeDeclaration(layout));
                Assert.Equal(expectedInBlock, DescribeDeclaration($"func F() {{ {layout} }}"));
            }
        }
    }

    [Fact]
    public void By_OnTheNextLine_DelegatesABaseType()
    {
        var unit = Parse("class C(let x: I) : I\n    by x {\n}");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var delegation = Assert.IsType<InterfaceDelegation>(Assert.Single(type.DelegationSpecifiers));
        Assert.Equal("I", Assert.IsType<SimpleTypeSyntax>(delegation.Type).Name.Value);
        Assert.Equal(TokenKind.ByKeyword, delegation.ByKeyword?.Kind);
        Assert.Equal("x", Assert.IsType<IdentifierExpression>(delegation.DelegateTarget).Name);
        Assert.NotNull(type.OpenBrace);
    }

    /// <summary>
    /// A struct can only list interfaces. What else is on the line of the type is parsed, for the
    /// binder to report.
    /// </summary>
    [Fact]
    public void BaseTypesOfAStruct_AreParsedWithArgumentsAndBy_OnTheirLine()
    {
        var type = Assert.IsType<StructDeclaration>(Assert.Single(Parse("struct S(let x: I) : I by x, B(1) { func F() { } }").Declarations));

        Assert.Collection(
            type.DelegationSpecifiers,
            static delegation => Assert.Equal(TokenKind.ByKeyword, Assert.IsType<InterfaceDelegation>(delegation).ByKeyword?.Kind),
            static constructor => Assert.Single(Assert.IsType<ConstructorDelegation>(constructor).Arguments));
        Assert.Single(type.Members);
    }

    [Theory]
    [InlineData("by.x()")]
    [InlineData("(1).ToString()")]
    public void LineAfterTheBaseTypeOfAStruct_IsAStatement(string next)
    {
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(Parse($"func F() {{\nstruct S : I\n{next}\n}}").Declarations));

        Assert.Equal(2, Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements.Length);
    }

    [Theory]
    [InlineData("class C : I by Make() { func F() { } }")]
    [InlineData("class C : I by a.b { func F() { } }")]
    [InlineData("class C : I by a.b\n{ func F() { } }")]
    [InlineData("class C : I by Make(a.b { 1 }) { func F() { } }")]
    public void Brace_AfterADelegateTarget_OpensTheBody(string source)
    {
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(Parse(source).Declarations));

        Assert.IsType<FunctionDeclaration>(Assert.Single(type.Members));
    }

    [Theory]
    [InlineData("let P: Int by e")]
    [InlineData("let P: Int\n    by e")]
    [InlineData("let P: Int\n\n    // comment\n\n    by\n    e")]
    public void By_AfterAPropertysType_DelegatesTheProperty(string source)
    {
        var topLevel = Assert.IsType<PropertyDeclaration>(Assert.Single(Parse(source).Declarations));
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(Parse($"class C {{\n{source}\n}}").Declarations));
        var member = Assert.IsType<PropertyDeclaration>(Assert.Single(type.Members));
        var local = Assert.IsType<LocalDeclarationStatement>(ParseStatement(source));

        foreach (var (by, target) in new[] { (topLevel.ByKeyword, topLevel.DelegateTarget), (member.ByKeyword, member.DelegateTarget), (local.ByKeyword, local.DelegateTarget) })
        {
            Assert.Equal(TokenKind.ByKeyword, by?.Kind);
            Assert.Equal("e", Assert.IsType<IdentifierExpression>(target).Name);
        }

        Assert.All([topLevel.Span.Length, member.Span.Length, local.Span.Length], length => Assert.Equal(source.Length, length));
    }
}
