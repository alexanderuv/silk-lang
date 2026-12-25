using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// The interface before the name of a member that implements one of its members explicitly (rule 4.10.6).
/// </summary>
public sealed class ParserExplicitInterfaceTests
{
    [Theory]
    [InlineData("override func A.F() { }", "A", "F")]
    [InlineData("override func Outer.A.F(n: Int): Int = n", "Outer.A", "F")]
    [InlineData("override func A<Int>.F() { }", "A<Int>", "F")]
    [InlineData("override func N.Outer<Int, String>.A<B<Int>>.F() { }", "N.Outer<Int, String>.A<B<Int>>", "F")]
    [InlineData("override func A.`get`() { }", "A", "get")]
    [InlineData("override func `func`.`let`() { }", "`func`", "let")]
    [InlineData("func A.F()", "A", "F")]
    [InlineData("func A\n.\nF() { }", "A", "F")]
    [InlineData("func F() { }", null, "F")]
    [InlineData("func F<T>() { }", null, "F")]
    public void Method_HasTheInterfaceBeforeItsName(string member, string? expected, string name)
    {
        var method = Assert.IsType<FunctionDeclaration>(ParseMember(member, out var source));

        AssertInterface(expected, method.ExplicitInterface, source);
        Assert.Equal(name, method.Name.Value);
    }

    [Theory]
    [InlineData("override let A.P: Int = 1", "A", "P")]
    [InlineData("override var Outer.A.P: Int\nget() = 1\nset(v) { }", "Outer.A", "P")]
    [InlineData("override var A<Int>.P = 1", "A<Int>", "P")]
    [InlineData("var A.P: Int", "A", "P")]
    [InlineData("var A.P: Int get", "A", "P")]
    [InlineData("var P: Int", null, "P")]
    public void Property_HasTheInterfaceBeforeItsName(string member, string? expected, string name)
    {
        var property = Assert.IsType<PropertyDeclaration>(ParseMember(member, out var source));

        AssertInterface(expected, property.ExplicitInterface, source);
        Assert.Equal(name, property.Name.Value);
    }

    /// <summary>
    /// A property of a primary constructor parses, so that the binder can say that it cannot be one.
    /// </summary>
    [Fact]
    public void ConstructorProperty_HasTheInterfaceBeforeItsName()
    {
        const string Source = "class C(override let Outer.A.P: Int, let Q: Int)";
        var parameters = Assert.IsType<ClassDeclaration>(Assert.Single(Parse(Source).Declarations)).PrimaryConstructor!.Parameters;

        AssertInterface("Outer.A", parameters[0].ExplicitInterface, Source);
        Assert.Equal("P", parameters[0].Name.Value);
        Assert.Null(parameters[1].ExplicitInterface);
    }

    [Theory]
    [InlineData("override func A.() { }")]
    [InlineData("override func A.B.() { }")]
    [InlineData("override let A.: Int = 1")]
    [InlineData("override let A.class: Int = 1")]
    public void MissingName_IsReportedOnce(string member)
    {
        Parse($"class C {{ {member} }}", out var diagnostics);

        Assert.Single(diagnostics);
    }

    /// <summary>
    /// At the top level and in a block, the form would be an extension function, which has no grammar yet.
    /// </summary>
    [Theory]
    [InlineData("func A.F() { }")]
    [InlineData("let A.P: Int = 1")]
    [InlineData("func Main() { let A.P: Int = 1 }")]
    public void OutsideATypeBody_IsNoDeclaration(string source)
    {
        Parse(source, out var diagnostics);

        Assert.NotEmpty(diagnostics);
    }

    private static CompilationUnit Parse(string source)
    {
        var unit = Parse(source, out var diagnostics);
        Assert.Empty(diagnostics);
        return unit;
    }

    private static CompilationUnit Parse(string source, out IReadOnlyList<Diagnostic> diagnostics)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        diagnostics = [.. parser.Diagnostics];
        TokenOwnership.AssertEveryTokenHasOneOwner(unit.Source, unit);
        return unit;
    }

    private static SyntaxNode ParseMember(string member, out string source)
    {
        source = $"class C {{ {member} }}";
        return Assert.Single(Assert.IsType<ClassDeclaration>(Assert.Single(Parse(source).Declarations)).Members);
    }

    private static void AssertInterface(string? expected, ExplicitInterface? actual, string source)
    {
        TypeSyntax? type = actual?.Type;
        Assert.Equal(expected, type is null ? null : source[type.Span.Start..type.Span.End]);
    }
}
