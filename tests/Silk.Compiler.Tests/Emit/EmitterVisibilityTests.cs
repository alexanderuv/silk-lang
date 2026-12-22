using System.Reflection;
using System.Reflection.Metadata;
using static Silk.Compiler.Tests.Emit.MetadataTestHelper;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// What the visibility of a declaration becomes in .NET (rules 10.5.2 and 10.5.5).
/// </summary>
public sealed class EmitterVisibilityTests
{
    [Theory]
    [InlineData("", TypeAttributes.NotPublic)]
    [InlineData("internal ", TypeAttributes.NotPublic)]
    [InlineData("private ", TypeAttributes.NotPublic)]
    [InlineData("public ", TypeAttributes.Public)]
    public void TopLevelType_IsPublicOnlyWithTheModifier(string modifier, TypeAttributes expected)
        => Inspect($"{modifier}class C\n{modifier}struct S\nfunc Main() {{ }}", reader =>
        {
            Assert.Equal(expected, VisibilityOf(reader, "C"));
            Assert.Equal(expected, VisibilityOf(reader, "S"));
        });

    [Theory]
    [InlineData("", TypeAttributes.NestedPublic)]
    [InlineData("internal ", TypeAttributes.NestedAssembly)]
    [InlineData("protected ", TypeAttributes.NestedFamily)]
    [InlineData("private ", TypeAttributes.NestedPrivate)]
    public void NestedType_HasTheVisibilityOfItsModifier(string modifier, TypeAttributes expected)
        => Inspect($"class Outer {{\n{modifier}class C\n{modifier}struct S }}\nfunc Main() {{ }}", reader =>
        {
            Assert.Equal(expected, VisibilityOf(reader, "C"));
            Assert.Equal(expected, VisibilityOf(reader, "S"));
        });

    [Theory]
    [InlineData("", TypeAttributes.NotPublic, MethodAttributes.Assembly)]
    [InlineData("internal ", TypeAttributes.NotPublic, MethodAttributes.Assembly)]
    [InlineData("private ", TypeAttributes.NotPublic, MethodAttributes.Assembly)]
    [InlineData("public ", TypeAttributes.Public, MethodAttributes.Public)]
    public void Program_IsPublicOnlyWithAPublicMember(string modifier, TypeAttributes type, MethodAttributes function)
        => Inspect($"public class C\n{modifier}func F(n: Int = 1) {{ }}\nfunc Main() {{ }}", reader =>
        {
            Assert.Equal(type, VisibilityOf(reader, "Program"));
            Assert.Equal(
                [("F", function), ("F$default", function), ("Main", MethodAttributes.Assembly)],
                AccessibilityOfMethods(reader, "Program"));
        });

    [Theory]
    [InlineData("", MethodAttributes.Public)]
    [InlineData("internal ", MethodAttributes.Assembly)]
    [InlineData("protected ", MethodAttributes.Family)]
    [InlineData("private ", MethodAttributes.Private)]
    public void Member_HasTheVisibilityOfItsModifier_AndSoHasItsStub(string modifier, MethodAttributes expected)
        => Inspect(
            $"class C {{\n{modifier}init(n: Int = 1) {{ }}\n{modifier}var P: Int = 1\n{modifier}var Q: Int\nget() = 1\n{modifier}func F(n: Int = 1) {{ }} }}\nfunc Main() {{ }}",
            reader =>
            {
                Assert.Equal(
                    [
                        (".ctor", expected), ("init$default", expected), ("get_P", expected), ("set_P", expected), ("get_Q", expected),
                        ("F", expected), ("F$default", expected),
                    ],
                    AccessibilityOfMethods(reader, "C"));
                var type = FindType(reader, "C");
                Assert.Equal(["P", "Q"], type.GetProperties().Select(property => reader.GetString(reader.GetPropertyDefinition(property).Name)));
                Assert.Equal(
                    FieldAttributes.Private,
                    reader.GetFieldDefinition(Assert.Single(type.GetFields())).Attributes);
            });

    [Fact]
    public void PrivatePropertyOfTheConstructor_HasPrivateAccessors()
        => Inspect("class C(private let P: Int, internal var Q: Int = 1)\nfunc Main() { }", static reader =>
        {
            Assert.Equal(
                [
                    (".ctor", MethodAttributes.Public), ("init$default", MethodAttributes.Public), ("get_P", MethodAttributes.Private),
                    ("get_Q", MethodAttributes.Assembly), ("set_Q", MethodAttributes.Assembly),
                ],
                AccessibilityOfMethods(reader, "C"));
            Assert.All(FindType(reader, "C").GetMethods().Skip(2).Select(reader.GetMethodDefinition), static accessor => Assert.True(accessor.Attributes.HasFlag(MethodAttributes.SpecialName)));
        });

    [Theory]
    [InlineData("var P: Int = 1\nprivate set", MethodAttributes.Public, MethodAttributes.Private)]
    [InlineData("var P: Int = 1\nprotected set(v) { field = v }", MethodAttributes.Public, MethodAttributes.Family)]
    [InlineData("internal var P: Int = 1\nprivate set", MethodAttributes.Assembly, MethodAttributes.Private)]
    public void Setter_HasItsOwnVisibility(string property, MethodAttributes getter, MethodAttributes setter)
        => Inspect($"class C {{\n{property} }}\nfunc Main() {{ }}", reader =>
            Assert.Equal([(".ctor", MethodAttributes.Public), ("get_P", getter), ("set_P", setter)], AccessibilityOfMethods(reader, "C")));

    private static TypeAttributes VisibilityOf(MetadataReader reader, string type)
        => FindType(reader, type).Attributes & TypeAttributes.VisibilityMask;

    private static IEnumerable<(string Name, MethodAttributes Accessibility)> AccessibilityOfMethods(MetadataReader reader, string type)
        => FindType(reader, type).GetMethods().Select(reader.GetMethodDefinition)
            .Select(method => (reader.GetString(method.Name), method.Attributes & MethodAttributes.MemberAccessMask));
}
