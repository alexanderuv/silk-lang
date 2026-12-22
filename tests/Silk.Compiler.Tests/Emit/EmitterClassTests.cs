using System.Reflection;
using System.Reflection.Metadata;
using Silk.Testing;
using static Silk.Compiler.Tests.Emit.MetadataTestHelper;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The type that a class of the program becomes, and the instructions that create its objects and
/// use their members (runtime semantics, appendix A).
/// </summary>
public sealed class EmitterClassTests
{
    private const string Counter = """
        namespace A.B
        class Counter(let Name: String, var Count: Int, unused: Long) {
            func Add(n: Int, by: Int = Count): Int = Count + n
        }
        func Main() { }
        """;

    [Fact]
    public void Class_IsASealedTypeThatExtendsObject() => Inspect(Counter, static reader =>
    {
        var type = FindType(reader, "Counter");
        Assert.Equal("A.B", reader.GetString(type.Namespace));
        Assert.Equal(
            TypeAttributes.Public | TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            type.Attributes);
        var baseType = reader.GetTypeReference((TypeReferenceHandle)type.BaseType);
        Assert.Equal(("System", "Object"), (reader.GetString(baseType.Namespace), reader.GetString(baseType.Name)));
        Assert.Empty(type.GetInterfaceImplementations());
        Assert.Empty(type.GetCustomAttributes());
    });

    [Fact]
    public void Class_HasItsConstructorAccessorsAndMethods_AndNoneIsMarkedReadOnly() => Inspect(Counter, static reader =>
    {
        const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        const MethodAttributes Method = MethodAttributes.Public | MethodAttributes.HideBySig;
        Assert.Equal(
            [
                (".ctor", Accessor | MethodAttributes.RTSpecialName, "", "Name, Count, unused"),
                ("get_Name", Accessor, "CompilerGeneratedAttribute", ""),
                ("get_Count", Accessor, "CompilerGeneratedAttribute", ""),
                ("set_Count", Accessor, "CompilerGeneratedAttribute", "value"),
                ("Add", Method, "", "n, by"),
                ("Add$default", Method, "CompilerGeneratedAttribute", "n, by, $mask0"),
            ],
            FindType(reader, "Counter").GetMethods().Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name))))));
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
    public void Constructor_StoresTheProperties_ThenCallsThatOfObject()
        => Assert.Equal(
            ["ldarg.0", "ldarg.1", "stfld <A>k__BackingField", "ldarg.0", "ldarg.3", "stfld <B>k__BackingField", "ldarg.0", "call Object::.ctor", "ret"],
            InstructionsOf("class C(let A: Int, unused: Int, var B: Int)\nfunc Main() { }", "C", ".ctor", "A, unused, B"));

    [Fact]
    public void Object_IsCreatedWithNewobj_AndPassedByReference()
        => Assert.Equal(
            ["ldc.i4.1", "newobj .ctor", "stloc.0", "ldloc.0", "call F", "ret"],
            ILReader.Instructions("class C(let A: Int)\nfunc F(c: C) { }\nfunc Main() { let c = C(1); F(c) }"));

    [Fact]
    public void DefaultsOfAConstructor_AreComputedByAStaticMethod_AndAppliedByAParameterlessConstructor()
    {
        const string Source = "class C(let A: Int = 1, let B: Long = 2)\nfunc Main() { C(B: 3) }";
        ILReader.AssertInOrder(ILReader.Instructions(Source), "call init$default", "newobj .ctor(A, B)");
        Assert.Equal(
            ["ldarg.0", "ldloca.s 0", "ldloca.s 1", "ldc.i4.3", "call init$default", "ldloc.0", "ldloc.1", "call .ctor(A, B)", "ret"],
            InstructionsOf(Source, "C", ".ctor", ""));
    }

    private const string Members = """
        class C(var A: Int) {
            func Own(): Int = A + self.A
            func Set(n: Int) { A = n }
            func Bump() { A++ }
            func Call(): Int = Own()
            func Me(): C = self
            func Pad(by: Int = A): Int = by
            func Padded(): Int = Pad()
        }
        func Outside(c: C): Int { c.A = 1; c.Pad(); return c.Own() }
        func Main() { }
        """;

    [Theory]
    [InlineData("Own", "ldarg.0", "callvirt get_A", "ldarg.0", "callvirt get_A", "add", "ret")]
    [InlineData("Set", "ldarg.0", "ldarg.1", "callvirt set_A", "ret")]
    [InlineData("Call", "ldarg.0", "callvirt Own", "ret")]
    [InlineData("Me", "ldarg.0", "ret")]
    [InlineData("Padded", "ldarg.0", "ldc.i4.0", "ldc.i4.1", "callvirt Pad$default", "ret")]
    [InlineData(
        "Outside",
        "ldarg.0", "ldc.i4.1", "callvirt set_A",
        "ldarg.0", "ldc.i4.0", "ldc.i4.1", "callvirt Pad$default", "pop",
        "ldarg.0", "callvirt Own", "ret")]
    public void Members_AreCalledVirtually_AlsoOnSelf(string method, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions(Members, method));

    [Theory]
    [InlineData("Same", "ldarg.0", "ldarg.1", "ceq", "ret")]
    [InlineData("Equal", "call EqualityComparer<C>::get_Default", "ldarg.0", "ldarg.1", "callvirt EqualityComparer<C>::Equals", "ret")]
    [InlineData("EqualAny", "call EqualityComparer<Object>::get_Default", "ldarg.0", "ldarg.1", "callvirt EqualityComparer<Object>::Equals", "ret")]
    [InlineData("Held", "ldarg.0", "ret")]
    [InlineData("Text", "ldarg.0", "callvirt Object::ToString", "ret")]
    [InlineData("Hash", "ldarg.0", "callvirt Object::GetHashCode", "ret")]
    [InlineData("IsEqual", "ldarg.0", "ldarg.1", "callvirt Object::Equals", "ret")]
    [InlineData("Kind", "ldarg.0", "callvirt Object::GetType", "ret")]
    public void Object_IsComparedConvertedAndUsedAsAnyWithoutBoxing(string method, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions("""
            class C {
                func Same(other: C): Bool = self === other
                func Equal(other: C): Bool = self == other
                func EqualAny(other: Any): Bool = self == other
                func Held(): Any = self
                func Text(): String = ToString()
                func Hash(): Int = self.GetHashCode()
                func IsEqual(other: Any): Bool = Equals(other)
                func Kind(): Type = GetType()
            }
            func Main() { }
            """, method));

    [Fact]
    public void DefaultStub_CallsItsMethodOnTheObject()
        => Assert.Equal(["ldarg.0", "ldarg.1", "callvirt Pad", "ret"], InstructionsOf(Members, "C", "Pad$default", "by, $mask0").TakeLast(4));
}
