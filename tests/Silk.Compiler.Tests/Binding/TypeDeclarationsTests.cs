using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class TypeDeclarationsTests
{
    [Fact]
    public void Declare_GivesTheTypesInSourceOrder_EachBeforeThoseNestedInIt()
    {
        var types = Declare(
            """
            namespace App.Shapes
            class Outer {
                class Inner { struct Point(let x: Int) }
                interface Shape
            }
            struct Last
            """);

        Assert.Equal("App.Shapes", types.Namespace);
        Assert.Equal(["Outer", "Inner", "Point", "Shape", "Last"], types.InOrder.Select(static type => type.Name));
    }

    [Fact]
    public void BodyOf_HasTheNestedTypes_AndIsInsideTheScopeOfTheMembers()
    {
        var types = Declare("class Outer { class Inner }");
        var (outer, inner) = (types.InOrder[0], types.InOrder[1]);

        Assert.Same(inner, types.BodyOf(outer).LookupLocalType("Inner"));
        Assert.Null(types.MembersOf(outer).LookupType("Inner"));
        Assert.Same(types.MembersOf(outer), types.BodyOf(outer).Parent);
        Assert.Same(types.BodyOf(outer), types.MembersOf(inner).Parent);
    }

    [Theory]
    [InlineData("class Point; struct Point")]
    [InlineData("class Point; class Point<T>")]
    [InlineData("class Point<T>")]
    [InlineData("enum Point { A }")]
    public void Find_NameWithoutOneTypeThatCanBeUsed_IsErroneous(string source)
        => Assert.Equal(TypeSymbol.Error, Declare(source).Find("Point"));

    [Theory]
    [InlineData("class Outer { class Inner; let Inner = 1 }", "Inner")]
    [InlineData("class Outer(let Inner: Int) { class Inner }", "Inner")]
    [InlineData("class Outer { class Outer }", "Outer")]
    [InlineData("class Outer { class ToString }", "ToString")]
    [InlineData("class Outer { class MemberwiseClone }", "MemberwiseClone")]
    [InlineData("struct Outer { class Inner }", "Inner")]
    public void BodyOf_NameThatNoNestedTypeCanHave_IsErroneous(string source, string name)
    {
        var types = Declare(source);

        Assert.Equal(TypeSymbol.Error, types.BodyOf(types.InOrder[0]).LookupLocalType(name));
    }

    [Fact]
    public void Find_NameThatIsNotDeclared_IsNull() => Assert.Null(Declare("class Point").Find("Line"));

    private static TypeDeclarations Declare(string source)
    {
        var types = new TypeDeclarations(new TopLevelScope(new GlobalScope()), TestReferences.Core);
        types.Declare(new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source))).Parse());
        return types;
    }
}
