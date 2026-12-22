using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The type that a struct of the program becomes, and the instructions that create it and read its
/// properties (runtime semantics 10.3 and appendix A).
/// </summary>
public sealed class EmitterStructTests
{
    private const string Counter = """
        namespace A.B
        struct Counter(let Name: String, var Count: Int, unused: Long)
        struct Holder(let Held: Counter)
        func Main() { }
        """;

    [Fact]
    public void Struct_IsAValueTypeInItsNamespace() => Inspect(Counter, static reader =>
    {
        Assert.Equal(
            [("", "<Module>"), ("A.B", "Program"), ("A.B", "Counter"), ("A.B", "Holder")],
            reader.TypeDefinitions.Select(reader.GetTypeDefinition).Select(type => (reader.GetString(type.Namespace), reader.GetString(type.Name))));

        var type = FindType(reader, "Counter");
        Assert.Equal(
            TypeAttributes.Public | TypeAttributes.SequentialLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            type.Attributes);
        var baseType = reader.GetTypeReference((TypeReferenceHandle)type.BaseType);
        Assert.Equal(("System", "ValueType"), (reader.GetString(baseType.Namespace), reader.GetString(baseType.Name)));
    });

    [Fact]
    public void Property_HasAPrivateBackingField_ReadOnlyForALet() => Inspect(Counter, static reader =>
        Assert.Equal(
            [
                ("<Name>k__BackingField", FieldAttributes.Private | FieldAttributes.InitOnly, "CompilerGeneratedAttribute"),
                ("<Count>k__BackingField", FieldAttributes.Private, "CompilerGeneratedAttribute"),
            ],
            FindType(reader, "Counter").GetFields().Select(reader.GetFieldDefinition).Select(field => (
                reader.GetString(field.Name), field.Attributes, AttributesOf(reader, field.GetCustomAttributes())))));

    [Fact]
    public void Property_HasAccessors_WithoutASetterForALet() => Inspect(Counter, static reader =>
    {
        const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        var type = FindType(reader, "Counter");

        Assert.Equal(
            [
                (".ctor", Accessor | MethodAttributes.RTSpecialName, "", "Name, Count, unused"),
                ("get_Name", Accessor, "CompilerGeneratedAttribute", ""),
                ("get_Count", Accessor, "CompilerGeneratedAttribute", ""),
                ("set_Count", Accessor, "CompilerGeneratedAttribute", "value"),
            ],
            type.GetMethods().Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name))))));

        Assert.Equal(
            [("Name", "get_Name", null), ("Count", "get_Count", "set_Count")],
            type.GetProperties().Select(reader.GetPropertyDefinition).Select(property => (
                reader.GetString(property.Name), NameOf(property.GetAccessors().Getter), NameOf(property.GetAccessors().Setter))));

        string? NameOf(MethodDefinitionHandle method) => method.IsNil ? null : reader.GetString(reader.GetMethodDefinition(method).Name);
    });

    [Fact]
    public void Constructor_StoresTheArgumentsOfTheProperties()
        => Assert.Equal(
            ["ldarg.0", "ldarg.1", "stfld <A>k__BackingField", "ldarg.0", "ldarg.3", "stfld <B>k__BackingField", "ret"],
            ILReader.Instructions("struct S(let A: Int, unused: Int, var B: Int)\nfunc Main() { }", ".ctor"));

    [Fact]
    public void Accessors_UseTheBackingField()
    {
        const string Source = "struct S(var A: Int)\nfunc Main() { }";

        Assert.Equal(["ldarg.0", "ldfld <A>k__BackingField", "ret"], ILReader.Instructions(Source, "get_A"));
        Assert.Equal(["ldarg.0", "ldarg.1", "stfld <A>k__BackingField", "ret"], ILReader.Instructions(Source, "set_A"));
    }

    [Fact]
    public void Property_OfAVariableOrParameter_IsReadThroughItsAddress()
    {
        const string Source = """
            struct S(let A: Int)
            func F(p: S): Int { let l = p; return l.A + p.A }
            func Main() { }
            """;

        Assert.Equal(
            ["ldarg.0", "stloc.0", "ldloca.s 0", "call get_A", "ldarga.s 0", "call get_A", "add", "ret"],
            ILReader.Instructions(Source, "F"));
    }

    [Fact]
    public void Property_OfANewStruct_IsReadThroughATemporary()
        => ILReader.AssertContainsRun(
            ILReader.Instructions("struct S(let A: Int)\nfunc Main() { let a = S(1).A }"),
            "ldc.i4.1", "newobj .ctor", "stloc.1", "ldloca.s 1", "call get_A");

    [Fact]
    public void OmittedStructArgument_IsPassedAsItsZeroValue()
        => ILReader.AssertContainsRun(
            ILReader.Instructions("struct S(let A: Int)\nfunc F(s: S = S(1)): Int = s.A\nfunc Main() { F() }"),
            "ldloca.s 0", "initobj S", "ldloc.0", "ldc.i4.1", "call F$default");

    private const string Methods = """
        struct S(let A: Int) {
            func Add(n: Int): Int = A + n
            func Pad(n: Int, by: Int = A, text: String = "a"): Int = Add(by)
            func Me(): S = self
        }
        func Main() { S(1).Pad(2) }
        """;

    [Fact]
    public void Method_IsAnInstanceMethodOfTheStruct_FollowedByItsStub() => Inspect(Methods, static reader =>
        Assert.Equal(
            [
                ("Add", MethodAttributes.Public | MethodAttributes.HideBySig, "", "n"),
                ("Pad", MethodAttributes.Public | MethodAttributes.HideBySig, "", "n, by, text"),
                ("Pad$default", MethodAttributes.Public | MethodAttributes.HideBySig, "CompilerGeneratedAttribute", "n, by, text, $mask0"),
                ("Me", MethodAttributes.Public | MethodAttributes.HideBySig, "", ""),
            ],
            FindType(reader, "S").GetMethods().Skip(2).Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name)))))));

    [Fact]
    public void Method_UsesItsStructThroughArgumentZero_AndItsParametersAfterIt()
        => Assert.Equal(["ldarg.0", "call get_A", "ldarg.1", "add", "ret"], ILReader.Instructions(Methods, "Add"));

    [Fact]
    public void Self_AsAValue_IsACopy()
        => Assert.Equal(["ldarg.0", "ldobj S", "ret"], ILReader.Instructions(Methods, "Me"));

    [Fact]
    public void StubOfAMethod_ComputesDefaultsFromTheStruct_ThenCallsTheMethodOnIt()
        => Assert.Equal(
            [
                "ldarg.s 4", "ldc.i4.2", "and", "brfalse label", "ldarg.0", "call get_A", "starg.s 2",
                "ldarg.s 4", "ldc.i4.4", "and", "brfalse label", "ldstr \"a\"", "starg.s 3",
                "ldarg.0", "ldarg.1", "ldarg.2", "ldarg.3", "call Pad", "ret",
            ],
            ILReader.Instructions(Methods, "Pad$default"));

    [Fact]
    public void CallOmittingADefault_PassesTheReceiverToTheStub()
        => ILReader.AssertContainsRun(
            ILReader.Instructions(Methods),
            "stloc.0", "ldloca.s 0", "ldc.i4.2", "ldc.i4.0", "ldnull", "ldc.i4.6", "call Pad$default");

    [Fact]
    public void AddressOfAParameterOfAMethod_CountsTheStruct()
        => ILReader.AssertContainsRun(
            ILReader.Instructions("struct S(let A: Int) { func F(n: Int, o: S): Int = o.A }\nfunc Main() { }", "F"),
            "ldarga.s 2", "call get_A");

    private const string Mutations = """
        struct S(var A: Int, let B: Int) {
            mutating func Up(by: Int = A): Int { A += by; return A }
            mutating func Clear() { self = S(0, 0) }
            func Get(): Int = A
        }
        func Assign(p: S) { var v = p; v.A = 1 }
        func Add(p: S) { var v = p; v.A += 2 }
        func Call(p: S) { var v = p; v.Up(3); v.Clear(); v.Get(); p.Get() }
        func Omit(p: S) { var v = p; v.Up() }
        func Main() { S(1, 2).Get() }
        """;

    [Theory]
    [InlineData("Assign", "ldarg.0", "stloc.0", "ldloca.s 0", "ldc.i4.1", "call set_A", "ret")]
    [InlineData("Add", "ldarg.0", "stloc.0", "ldloca.s 0", "ldloca.s 0", "call get_A", "ldc.i4.2", "add", "call set_A", "ret")]
    [InlineData("Call", "ldarg.0", "stloc.0", "ldloca.s 0", "ldc.i4.3", "call Up", "pop", "ldloca.s 0", "call Clear", "ldloca.s 0", "call Get", "pop", "ldarga.s 0", "call Get", "pop", "ret")]
    [InlineData("Omit", "ldarg.0", "stloc.0", "ldloca.s 0", "ldc.i4.0", "ldc.i4.1", "call Up$default", "pop", "ret")]
    public void MemberOfAVariable_IsCalledOnItsAddress_WithoutACopy(string function, params string[] instructions)
        => Assert.Equal(instructions, ILReader.Instructions(Mutations, function));

    [Fact]
    public void ValueWithoutAnAddress_IsStoredInATemporary()
        => ILReader.AssertContainsRun(ILReader.Instructions(Mutations), "newobj .ctor", "stloc.0", "ldloca.s 0", "call Get");

    [Fact]
    public void AssignmentOfSelf_StoresTheStructAtItsAddress()
        => Assert.Equal(["ldarg.0", "ldc.i4.0", "ldc.i4.0", "newobj .ctor", "stobj S", "ret"], ILReader.Instructions(Mutations, "Clear"));

    private static void Inspect(string source, Action<MetadataReader> inspect)
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(source)));
        inspect(pe.GetMetadataReader());
    }

    private static TypeDefinition FindType(MetadataReader reader, string name)
        => reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(type => reader.GetString(type.Name) == name);

    /// <summary>
    /// Gets the names of the types of <paramref name="attributes"/>, separated by spaces.
    /// </summary>
    private static string AttributesOf(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => string.Join(' ', attributes
            .Select(handle => reader.GetMemberReference((MemberReferenceHandle)reader.GetCustomAttribute(handle).Constructor).Parent)
            .Select(type => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type).Name)));
}
