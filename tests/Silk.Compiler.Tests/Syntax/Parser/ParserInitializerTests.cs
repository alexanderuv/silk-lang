using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// The two members that start with <c>init</c> (rule 4.6.1): an initializer block, and, with
/// parentheses, an additional constructor, which may call another one in its header (rules 4.6 and 4.7.2).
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
            $"{Modifiers(constructor.Modifiers)}init({string.Join(", ", constructor.Parameters.Select(static parameter => parameter.Name.Value))}) {Describe(constructor.Call)}{{ {constructor.Body.Statements.Length} }}",
        PropertyDeclaration property => $"property {property.Name.Value}",
        ErrorNode => "error",
        _ => member.Description,
    };

    private static string Describe(ConstructorCall? call)
        => call is null ? "" : $": {(call.IsDelegation ? "self" : "super")}({call.Arguments.Count}) ";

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

    /// <summary>
    /// The header goes on over newlines until the body opens, and a <c>{</c> after the arguments is that of the body.
    /// </summary>
    [Theory]
    [InlineData("init(a: Int) : self(a, 1) { }", "init(a) : self(2) { 0 }")]
    [InlineData("init() : super() { return }", "init() : super(0) { 1 }")]
    [InlineData("private init()\n    : self(1)\n{\n}", "private init() : self(1) { 0 }")]
    [InlineData("init():\nself\n(\n1,\n2\n)\n{ }", "init() : self(2) { 0 }")]
    [InlineData("init() : self(if a { 1 } else { 2 }, { 3 }) { A = 1 }", "init() : self(2) { 1 }")]
    [InlineData("init() : self() { }; init { }\ninit() : super(1) { }", "init() : self(0) { 0 }", "init { 0 }", "init() : super(1) { 0 }")]
    public void HeaderOfAConstructor_MayCallAnother(string source, params string[] expected)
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
    [InlineData("init(a: Int) : { }", "Expected 'self' or 'super', got '{'")]
    [InlineData("init(a: Int) : C(1) { }", "Expected 'self' or 'super', got 'C'")]
    [InlineData("init(a: Int) : `self`(1) { }", "Expected 'self' or 'super', got '`self`'")]
    [InlineData("init(a: Int) : self { }", "Expected '(', got '{'")]
    [InlineData("init(a: Int) : self.init(1) { }", "Expected '(', got '.'")]
    [InlineData("init(a: Int) : super<B>(1) { }", "Expected '(', got '<'")]
    [InlineData("init(a: Int) : self@C(1) { }", "Expected '(', got '@'")]
    [InlineData("init(a: Int) : self(1 { }", "Expected ')', got '{'")]
    [InlineData("init(a: Int) : self(1)", "Expected '{', got '}'")]
    [InlineData("init(a: Int) : self(1) = 2", "Expected '{', got '='")]
    [InlineData("init(a: Int) : self(1), super(2) { }", "Expected '{', got ','")]
    [InlineData("init : self(1) { }", "Expected '(', got ':'")]
    public void MalformedInit_IsReportedOnce(string source, string error)
    {
        var (members, errors) = ParseMembers(source);

        Assert.Equal([error], errors);
        Assert.Equal("error", Describe(members[0]));
    }

    [Fact]
    public void Init_SpansItsModifiersAndItsBody()
    {
        var (members, _) = ParseMembers("private init { }\npublic init() { }\ninit() : self(1) { }");

        Assert.Equal([new TextSpan(10, 16), new TextSpan(27, 17), new TextSpan(45, 20)], members.Select(static member => member.Span));
        Assert.Equal(new TextSpan(54, 7), Assert.IsType<ConstructorDeclaration>(members[2]).Call?.Span);
    }
}
