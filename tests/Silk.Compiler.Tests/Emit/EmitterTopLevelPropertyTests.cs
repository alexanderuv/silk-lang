using System.Reflection;
using System.Reflection.Metadata;
using static Silk.Compiler.Tests.Emit.MetadataTestHelper;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The static members of <c>Program</c> that the top-level properties become, and the static
/// constructor that runs their initializers (rules 4.22.7, 10.5.2 and 10.5.5).
/// </summary>
public sealed class EmitterTopLevelPropertyTests
{
    private const TypeAttributes ProgramAttributes = TypeAttributes.Abstract | TypeAttributes.Sealed;

    private const MethodAttributes Accessor = MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    [Fact]
    public void Property_HasAStaticFieldAndStaticAccessors() => Inspect("""
        let A = 1
        var B: Int = 2
        var C: Int
            get() = 3
        func Main() { }
        """, static reader =>
    {
        var program = FindType(reader, "Program");
        Assert.Equal(ProgramAttributes, program.Attributes);
        Assert.Equal(
            [
                ("<A>k__BackingField", FieldAttributes.Private | FieldAttributes.Static | FieldAttributes.InitOnly, "CompilerGeneratedAttribute"),
                ("<B>k__BackingField", FieldAttributes.Private | FieldAttributes.Static, "CompilerGeneratedAttribute"),
            ],
            program.GetFields().Select(reader.GetFieldDefinition)
                .Select(field => (reader.GetString(field.Name), field.Attributes, AttributesOf(reader, field.GetCustomAttributes()))));
        Assert.Equal(
            [
                (".cctor", MethodAttributes.Private | MethodAttributes.RTSpecialName | Accessor, ""),
                ("get_A", MethodAttributes.Assembly | Accessor, "CompilerGeneratedAttribute"),
                ("get_B", MethodAttributes.Assembly | Accessor, "CompilerGeneratedAttribute"),
                ("set_B", MethodAttributes.Assembly | Accessor, "CompilerGeneratedAttribute"),
                ("get_C", MethodAttributes.Assembly | Accessor, ""),
                ("Main", MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig, ""),
            ],
            program.GetMethods().Select(reader.GetMethodDefinition)
                .Select(method => (reader.GetString(method.Name), method.Attributes, AttributesOf(reader, method.GetCustomAttributes()))));
        Assert.Equal(
            [("A", "get_A", null), ("B", "get_B", "set_B"), ("C", "get_C", null)],
            program.GetProperties().Select(reader.GetPropertyDefinition).Select(property =>
            {
                Assert.False(reader.GetBlobReader(property.Signature).ReadSignatureHeader().IsInstance);
                var accessors = property.GetAccessors();
                return (reader.GetString(property.Name), NameOf(accessors.Getter), accessors.Setter.IsNil ? null : NameOf(accessors.Setter));
            }));

        string NameOf(MethodDefinitionHandle method) => reader.GetString(reader.GetMethodDefinition(method).Name);
    });

    [Theory]
    [InlineData("")]
    [InlineData("var A: Int get() = 1")]
    public void Program_HasNoStaticConstructor_WithoutAnInitializer(string property)
        => Inspect($"{property}\nfunc Main() {{ }}", static reader =>
        {
            var program = FindType(reader, "Program");
            Assert.Equal(ProgramAttributes | TypeAttributes.BeforeFieldInit, program.Attributes);
            Assert.DoesNotContain(".cctor", program.GetMethods().Select(method => reader.GetString(reader.GetMethodDefinition(method).Name)));
        });

    [Theory]
    [InlineData("", TypeAttributes.NotPublic, MethodAttributes.Assembly, MethodAttributes.Assembly)]
    [InlineData("internal ", TypeAttributes.NotPublic, MethodAttributes.Assembly, MethodAttributes.Assembly)]
    [InlineData("private ", TypeAttributes.NotPublic, MethodAttributes.Assembly, null)]
    [InlineData("public ", TypeAttributes.Public, MethodAttributes.Public, MethodAttributes.Assembly)]
    public void Accessors_HaveTheVisibilityOfTheirModifiers_AndProgramIsPublicWithAPublicOne(
        string modifier, TypeAttributes program, MethodAttributes getter, MethodAttributes? setter)
        => Inspect($"{modifier}var A: Int = 1{(setter is null ? "" : "\nprivate set")}\nfunc Main() {{ }}", reader =>
        {
            var type = FindType(reader, "Program");
            Assert.Equal(program, type.Attributes & TypeAttributes.VisibilityMask);
            Assert.Equal(
                [("get_A", getter), ("set_A", setter ?? MethodAttributes.Assembly)],
                type.GetMethods().Select(reader.GetMethodDefinition)
                    .Select(method => (Name: reader.GetString(method.Name), method.Attributes & MethodAttributes.MemberAccessMask))
                    .Where(static method => method.Name.EndsWith("_A", StringComparison.Ordinal)));
        });

    [Fact]
    public void Instructions_UseTheStaticFieldOnlyInTheConstructorAndTheAccessors()
    {
        const string Source = """
            var A = 1
            let B = A
            func Main() { A = B }
            """;

        Assert.Equal(
            ["ldc.i4.1", "stsfld <A>k__BackingField", "call get_A", "stsfld <B>k__BackingField", "ret"],
            ILReader.Instructions(Source, ".cctor"));
        Assert.Equal(["ldsfld <A>k__BackingField", "ret"], ILReader.Instructions(Source, "get_A"));
        Assert.Equal(["ldarg.0", "stsfld <A>k__BackingField", "ret"], ILReader.Instructions(Source, "set_A"));
        Assert.Equal(["call get_B", "call set_A", "ret"], ILReader.Instructions(Source));
    }
}
