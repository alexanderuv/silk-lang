using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// The two members that start with <c>init</c> (rule 4.6.1): an initializer block, and, with
/// parentheses, an additional constructor.
/// </summary>
public sealed class ParserInitializerTests
{
    private static (IReadOnlyList<SyntaxNode> Members, string[] Errors) ParseMembers(string members)
    {
        var text = SourceText.From($"class C {{\n{members}\n}}");
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return (Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members, [.. parser.Diagnostics.Select(static diagnostic => diagnostic.Message)]);
    }

    private static string Describe(SyntaxNode member) => member switch
    {
        InitializerBlock block => $"{Modifiers(block.Modifiers)}init {{ {block.Body.Statements.Length} }}",
        ConstructorDeclaration constructor =>
            $"{Modifiers(constructor.Modifiers)}init({string.Join(", ", constructor.Parameters.Select(static parameter => parameter.Name.Value))}) {{ {constructor.Body.Statements.Length} }}",
        PropertyDeclaration property => $"property {property.Name.Value}",
        ErrorNode => "error",
        _ => member.Description,
    };

    private static string Modifiers(IEnumerable<Modifier> modifiers)
        => string.Concat(modifiers.Select(static modifier => $"{modifier.Kind} ".ToLowerInvariant()));

    [Theory]
    [InlineData("init { }", "init { 0 }")]
    [InlineData("init { A = 1; B = 2 }", "init { 2 }")]
    [InlineData("init\n{\nA = 1\n}", "init { 1 }")]
    [InlineData("private init { }", "private init { 0 }")]
    [InlineData("init() { }", "init() { 0 }")]
    [InlineData("init(a: Int, b: String = \"\") { return }", "init(a, b) { 1 }")]
    [InlineData("private init(\na: Int\n)\n{ }", "private init(a) { 0 }")]
    [InlineData("let A: Int\ninit { A = 1 }\nlet B: Int = F()\ninit { }\ninit() { }", "property A", "init { 1 }", "property B", "init { 0 }", "init() { 0 }")]
    public void Init_IsABlock_OrWithParenthesesAConstructor(string source, params string[] expected)
    {
        var (members, errors) = ParseMembers(source);

        Assert.Empty(errors);
        Assert.Equal(expected, members.Select(Describe));
    }

    [Theory]
    [InlineData("init", "Expected '(', got '}'")]
    [InlineData("init = 1", "Expected '(', got '='")]
    [InlineData("init(a: Int)", "Expected '{', got '}'")]
    [InlineData("init(a: Int) = 1", "Expected '{', got '='")]
    [InlineData("init(a Int) { }", "Expected ':' after parameter name")]
    public void MalformedInit_IsReportedOnce(string source, string error)
    {
        var (members, errors) = ParseMembers(source);

        Assert.Equal([error], errors);
        Assert.Equal("error", Describe(members[0]));
    }

    [Fact]
    public void Init_SpansItsModifiersAndItsBody()
    {
        var (members, _) = ParseMembers("private init { }\npublic init() { }");

        Assert.Equal([new TextSpan(10, 16), new TextSpan(27, 17)], members.Select(static member => member.Span));
    }
}
