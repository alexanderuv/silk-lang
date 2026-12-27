using System.Reflection;
using System.Reflection.Metadata;
using Silk.Testing;
using static Silk.Compiler.Tests.Emit.MetadataTestHelper;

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
            TypeAttributes.NotPublic | TypeAttributes.SequentialLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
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
                (".ctor", MethodAttributes.Private | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, "CompilerGeneratedAttribute", "source, Name, Count"),
                ("get_Name", Accessor, "CompilerGeneratedAttribute IsReadOnlyAttribute", ""),
                ("get_Count", Accessor, "CompilerGeneratedAttribute IsReadOnlyAttribute", ""),
                ("set_Count", Accessor, "CompilerGeneratedAttribute", "value"),
            ],
            type.GetMethods().Take(5).Select(reader.GetMethodDefinition).Select(method => (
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
            InstructionsOf("struct S(let A: Int, unused: Int, var B: Int)\nfunc Main() { }", "S", ".ctor", "A, unused, B"));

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
            "ldc.i4.1", "newobj .ctor(A)", "stloc.1", "ldloca.s 1", "call get_A");

    [Fact]
    public void OmittedStructArgument_IsPassedAsItsZeroValue()
        => ILReader.AssertContainsRun(
            ILReader.Instructions("struct S(let A: Int)\nfunc F(s: S = S(1)): Int = s.A\nfunc Main() { F() }"),
            "ldloca.s 0", "initobj S", "ldloc.0", "ldc.i4.1", "call F$default");

    private const string Defaults = """
        struct S(n: Int, let A: Int = n, let B: Long = A)
        struct T(let A: Int = 1, let B: S = S(A))
        func Main() { S(5, B: 6L) }
        """;

    [Fact]
    public void ConstructorWithDefaults_IsFollowedByAStaticMethodThatComputesThem_AndAConstructorThatAppliesThemAll() => Inspect(Defaults, static reader =>
    {
        const MethodAttributes Constructor = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName;
        const MethodAttributes Static = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Static;

        Assert.Equal(
            [
                (".ctor", Constructor, "", "n, A, B"),
                ("init$default", Static, "CompilerGeneratedAttribute", "n, A, B, $mask0"),
            ],
            MethodsOf("S").Take(2));
        Assert.Equal(
            [
                (".ctor", Constructor, "", "A, B"),
                ("init$default", Static, "CompilerGeneratedAttribute", "A, B, $mask0"),
                (".ctor", Constructor, "CompilerGeneratedAttribute", ""),
            ],
            MethodsOf("T").Take(3));
        Assert.DoesNotContain(MethodsOf("S").Skip(2), static method => method.Name == ".ctor" && method.Parameters.Length == 0);

        IEnumerable<(string Name, MethodAttributes Attributes, string Custom, string Parameters)> MethodsOf(string type)
            => FindType(reader, type).GetMethods().Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name)))));
    });

    [Fact]
    public void DefaultsOfAConstructor_AreStoredInTheVariablesOfTheCaller()
        => Assert.Equal(
            [
                "ldarg.3", "ldc.i4.2", "and", "brfalse label", "ldarg.0", "stloc.0", "ldarg.1", "ldloc.0", "stobj Int32",
                "ldarg.3", "ldc.i4.4", "and", "brfalse label", "ldarg.1", "ldobj Int32", "conv.i8", "stloc.1", "ldarg.2", "ldloc.1", "stobj Int64",
                "ret",
            ],
            InstructionsOf(Defaults, "S", "init$default", "n, A, B, $mask0"));

    // The JIT of .NET 10 can lose a change of a struct whose address is on the stack across a branch.
    private const string Changes = """
        struct S(var A: Int) {
            mutating func Add(n: Int, m: Int) { A = m }
            mutating func Assign(b: Bool) { A = b ? 1 : 2 }
            mutating func AssignPlain(n: Int) { A = n }
            mutating func Replace(b: Bool) { self = b ? S(1) : S(2) }
            mutating func Call(b: Bool) { Add(A, b ? 1 : 2) }
            mutating func CallPlain(b: Bool) { Add(A, 2) }
            mutating func Narrow(d: Double) { Add(d.ToInt16(), 2) }
        }
        func Main() { }
        """;

    [Theory]
    [InlineData("Assign", "ldarg.1", "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "stloc.0", "ldarg.0", "ldloc.0", "stfld <A>k__BackingField", "ret")]
    [InlineData("AssignPlain", "ldarg.0", "ldarg.1", "stfld <A>k__BackingField", "ret")]
    [InlineData("Replace", "ldarg.1", "brfalse label", "ldc.i4.1", "newobj .ctor(A)", "br label", "ldc.i4.2", "newobj .ctor(A)", "stloc.0", "ldarg.0", "ldloc.0", "stobj S", "ret")]
    [InlineData("Call", "ldarg.0", "ldfld <A>k__BackingField", "stloc.0", "ldarg.1", "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "stloc.1", "ldarg.0", "ldloc.0", "ldloc.1", "call Add", "ret")]
    [InlineData("CallPlain", "ldarg.0", "ldarg.0", "ldfld <A>k__BackingField", "ldc.i4.2", "call Add", "ret")]
    public void ValueThatBranches_IsEvaluatedBeforeTheAddressOfTheStructIsPushed(string method, params string[] expected)
        => Assert.Equal(expected, InstructionsOf(Changes, "S", method, method == "AssignPlain" ? "n" : "b"));

    [Fact]
    public void ConversionThatBranches_IsEvaluatedBeforeTheAddressOfTheStructIsPushed()
        => Assert.Equal(["stloc.0", "ldarg.0", "ldloc.0", "ldc.i4.2", "call Add", "ret"], InstructionsOf(Changes, "S", "Narrow", "d").TakeLast(6));

    [Fact]
    public void CreationOmittingADefault_KeepsTheArgumentsInLocals()
        => ILReader.AssertContainsRun(
            ILReader.Instructions(Defaults),
            "ldc.i4.5", "stloc.0", "ldc.i8 6", "stloc.2",
            "ldloc.0", "ldloca.s 1", "ldloca.s 2", "ldc.i4.2", "call init$default",
            "ldloc.0", "ldloc.1", "ldloc.2", "newobj .ctor(n, A, B)");

    [Fact]
    public void ParameterlessConstructor_CallsThePrimaryOneWithEveryDefault()
        => Assert.Equal(
            [
                "ldarg.0", "ldloca.s 0", "ldloca.s 1", "ldc.i4.3", "call init$default",
                "ldloc.0", "ldloc.1", "call .ctor(A, B)", "ret",
            ],
            InstructionsOf(Defaults, "T", ".ctor", ""));

    [Fact]
    public void CreationWithEveryArgument_CallsTheConstructorDirectly()
        => ILReader.AssertContainsRun(
            ILReader.Instructions("struct S(let A: Int, let B: Int = 1)\nfunc Main() { S(1, 2) }"),
            "ldc.i4.1", "ldc.i4.2", "newobj .ctor(A, B)");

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
                ("Add", MethodAttributes.Public | MethodAttributes.HideBySig, "IsReadOnlyAttribute", "n"),
                ("Pad", MethodAttributes.Public | MethodAttributes.HideBySig, "IsReadOnlyAttribute", "n, by, text"),
                ("Pad$default", MethodAttributes.Public | MethodAttributes.HideBySig, "CompilerGeneratedAttribute IsReadOnlyAttribute", "n, by, text, $mask0"),
                ("Me", MethodAttributes.Public | MethodAttributes.HideBySig, "IsReadOnlyAttribute", ""),
            ],
            FindType(reader, "S").GetMethods().Skip(3).Take(4).Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name)))))));

    [Fact]
    public void Method_UsesItsStructThroughArgumentZero_AndItsParametersAfterIt()
        => Assert.Equal(["ldarg.0", "ldfld <A>k__BackingField", "ldarg.1", "add", "ret"], ILReader.Instructions(Methods, "Add"));

    [Fact]
    public void Self_AsAValue_IsACopy()
        => Assert.Equal(["ldarg.0", "ldobj S", "ret"], ILReader.Instructions(Methods, "Me"));

    [Fact]
    public void StubOfAMethod_ComputesDefaultsFromTheStruct_ThenCallsTheMethodOnIt()
        => Assert.Equal(
            [
                "ldarg.s 4", "ldc.i4.2", "and", "brfalse label", "ldarg.0", "ldfld <A>k__BackingField", "starg.s 2",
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
            "ldarga.s 2", "ldfld <A>k__BackingField");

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
        => ILReader.AssertContainsRun(ILReader.Instructions(Mutations), "newobj .ctor(A, B)", "stloc.0", "ldloca.s 0", "call Get");

    [Fact]
    public void AssignmentOfSelf_StoresTheStructAtItsAddress()
        => Assert.Equal(["ldarg.0", "ldc.i4.0", "ldc.i4.0", "newobj .ctor(A, B)", "stobj S", "ret"], ILReader.Instructions(Mutations, "Clear"));

    private const string Nested = """
        struct Counter(var Count: Int, let Id: Int) {
            mutating func Up(by: Int) { Count += by }
            mutating func Next(): Int { Count = Count + 1; return Count }
            func Get(): Int = self.Count
            func Other(p: Pair) { var v = p; v.A.Count = 5 }
        }
        struct Pair(var A: Counter, let B: Counter) {
            mutating func Reset() { A.Count = 0 }
            mutating func Change() { A.Up(2); self.A.Count += 3 }
            func Read(other: Pair): Int = A.Get() + B.Get() + other.A.Id
        }
        struct Outer(var P: Pair) { }
        func Assign(p: Pair) { var v = p; v.A.Count = 5 }
        func AssignLocal(p: Pair, n: Int) { var v = p; v.A.Count = n }
        func AssignValue(p: Pair) { var v = p; v.A.Count = Two() }
        func Add(p: Pair) { var v = p; v.A.Count += Two() }
        func Call(p: Pair) { var v = p; v.A.Up(Two()) }
        func Deep(o: Outer) { var v = o; v.P.A.Count = 5 }
        func Two(): Int = 2
        func Main() { }
        """;

    [Theory]
    [InlineData("Assign", "ldloca.s 0", "call get_A", "stloc.1", "ldloca.s 1", "ldc.i4.5", "call set_Count", "ldloca.s 0", "ldloc.1", "call set_A", "ret")]
    [InlineData("AssignLocal", "ldloca.s 0", "call get_A", "stloc.1", "ldloca.s 1", "ldarg.1", "call set_Count", "ldloca.s 0", "ldloc.1", "call set_A", "ret")]
    [InlineData("AssignValue", "call Two", "stloc.1", "ldloca.s 0", "call get_A", "stloc.2", "ldloca.s 2", "ldloc.1", "call set_Count", "ldloca.s 0", "ldloc.2", "call set_A", "ret")]
    [InlineData("Add", "ldloca.s 0", "call get_A", "stloc.1", "ldloca.s 1", "ldloca.s 1", "call get_Count", "call Two", "add", "call set_Count", "ldloca.s 0", "ldloc.1", "call set_A", "ret")]
    [InlineData("Call", "call Two", "stloc.1", "ldloca.s 0", "call get_A", "stloc.2", "ldloca.s 2", "ldloc.1", "call Up", "ldloca.s 0", "ldloc.2", "call set_A", "ret")]
    [InlineData(
        "Deep",
        "ldloca.s 0", "call get_P", "stloc.1", "ldloca.s 1", "call get_A", "stloc.2", "ldloca.s 2", "ldc.i4.5", "call set_Count",
        "ldloca.s 1", "ldloc.2", "call set_A", "ldloca.s 0", "ldloc.1", "call set_P", "ret")]
    public void StructInsideAStruct_ChangesInACopyThatIsStoredBackOnce(string function, params string[] instructions)
        => Assert.Equal(["ldarg.0", "stloc.0", .. instructions], ILReader.Instructions(Nested, function));

    [Fact]
    public void OwnPropertyOfAStructInsideAnother_IsStoredInTheFieldOfTheCopy()
        => Assert.Equal(
            [
                "ldarg.1", "stloc.0", "ldloca.s 0", "call get_A", "stloc.1",
                "ldloca.s 1", "ldc.i4.5", "stfld <Count>k__BackingField", "ldloca.s 0", "ldloc.1", "call set_A", "ret",
            ],
            ILReader.Instructions(Nested, "Other"));

    [Theory]
    [InlineData("Up", "ldarg.0", "ldarg.0", "ldfld <Count>k__BackingField", "ldarg.1", "add", "stfld <Count>k__BackingField", "ret")]
    [InlineData("Get", "ldarg.0", "ldfld <Count>k__BackingField", "ret")]
    [InlineData("Reset", "ldarg.0", "ldflda <A>k__BackingField", "ldc.i4.0", "call set_Count", "ret")]
    [InlineData(
        "Change",
        "ldarg.0", "ldflda <A>k__BackingField", "ldc.i4.2", "call Up",
        "ldarg.0", "ldflda <A>k__BackingField", "ldarg.0", "ldflda <A>k__BackingField", "call get_Count", "ldc.i4.3", "add", "call set_Count", "ret")]
    [InlineData(
        "Read",
        "ldarg.0", "ldflda <A>k__BackingField", "call Get", "ldarg.0", "ldflda <B>k__BackingField", "call Get", "add",
        "ldarga.s 1", "ldflda <A>k__BackingField", "call get_Id", "add", "ret")]
    public void BodyOfAStruct_UsesItsPropertiesThroughTheirBackingFields(string method, params string[] instructions)
        => Assert.Equal(instructions, ILReader.Instructions(Nested, method));

    [Fact]
    public void Struct_ImplementsIEquatableOfItself_AndHasTheMembersThatCompareIt() => Inspect(Counter, static reader =>
    {
        const MethodAttributes Override = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual;
        const MethodAttributes Operator = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.Static;
        var type = FindType(reader, "Holder");

        Assert.Equal(
            [
                ("Equals", Override | MethodAttributes.NewSlot | MethodAttributes.Final, "CompilerGeneratedAttribute IsReadOnlyAttribute", "other"),
                ("Equals", Override, "CompilerGeneratedAttribute IsReadOnlyAttribute", "obj"),
                ("GetHashCode", Override, "CompilerGeneratedAttribute IsReadOnlyAttribute", ""),
                ("op_Equality", Operator, "CompilerGeneratedAttribute", "left, right"),
                ("op_Inequality", Operator, "CompilerGeneratedAttribute", "left, right"),
            ],
            type.GetMethods().TakeLast(5).Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name))))));

        var implementation = reader.GetInterfaceImplementation(Assert.Single(type.GetInterfaceImplementations()));
        Assert.Equal(HandleKind.TypeSpecification, implementation.Interface.Kind);
        Assert.Empty(FindType(reader, "Program").GetInterfaceImplementations());
    });

    [Fact]
    public void GeneratedEquals_ComparesTheFieldsWithoutBoxing()
        => Assert.Equal(
            [
                "ldarg.0", "ldfld <N>k__BackingField", "ldarga.s 1", "ldfld <N>k__BackingField", "bne.un label",
                "ldarg.0", "ldfld <T>k__BackingField", "ldarga.s 1", "ldfld <T>k__BackingField", "call String::op_Equality", "brfalse label",
                "call EqualityComparer<Double>::get_Default",
                "ldarg.0", "ldfld <D>k__BackingField", "ldarga.s 1", "ldfld <D>k__BackingField",
                "callvirt EqualityComparer<Double>::Equals", "brfalse label",
                "call EqualityComparer<Inner>::get_Default",
                "ldarg.0", "ldfld <I>k__BackingField", "ldarga.s 1", "ldfld <I>k__BackingField",
                "callvirt EqualityComparer<Inner>::Equals", "brfalse label",
                "ldc.i4.1", "ret", "ldc.i4.0", "ret",
            ],
            InstructionsOf("struct S(let N: Int, let T: String, let D: Double, let I: Inner)\nstruct Inner\nfunc Main() { }", "S", "Equals", "other"));

    [Fact]
    public void GeneratedEqualsWithAnObject_CallsTheOtherOne()
        => Assert.Equal(
            ["ldarg.1", "isinst S", "brfalse label", "ldarg.0", "ldarg.1", "unbox.any S", "call Equals(other)", "ret", "ldc.i4.0", "ret"],
            InstructionsOf("struct S(let N: Int)\nfunc Main() { }", "S", "Equals", "obj"));

    /// <summary>
    /// Where the program declares the <c>Equals</c> with an object, the generated one with the struct calls it.
    /// </summary>
    [Fact]
    public void GeneratedEquals_CallsTheDeclaredOneWithAnObject()
    {
        const string Source = "struct S(let N: Int) {\noverride func Equals(value: Any?): Bool = false\noverride func GetHashCode(): Int = 1 }\nfunc Main() { }";

        Assert.Equal(["ldarg.0", "ldarg.1", "box S", "call Equals(value)", "ret"], InstructionsOf(Source, "S", "Equals", "other"));
        Assert.Equal(["ldc.i4.0", "ret"], InstructionsOf(Source, "S", "Equals", "value"));
    }

    [Fact]
    public void GeneratedGetHashCode_AddsEachFieldInOrder()
        => Assert.Equal(
            [
                "ldloca.s 0", "initobj HashCode",
                "ldloca.s 0", "ldarg.0", "ldfld <N>k__BackingField", "call HashCode::Add<Int32>",
                "ldloca.s 0", "ldarg.0", "ldfld <I>k__BackingField", "call HashCode::Add<Inner>",
                "ldloca.s 0", "call HashCode::ToHashCode", "ret",
            ],
            InstructionsOf("struct S(let N: Int, let I: Inner)\nstruct Inner\nfunc Main() { }", "S", "GetHashCode", ""));

    [Fact]
    public void GeneratedOperators_CallEquals()
    {
        const string Source = "struct S(let N: Int)\nfunc Main() { }";

        Assert.Equal(["ldarga.s 0", "ldarg.1", "call Equals(other)", "ret"], InstructionsOf(Source, "S", "op_Equality", "left, right"));
        Assert.Equal(
            ["ldarga.s 0", "ldarg.1", "call Equals(other)", "ldc.i4.0", "ceq", "ret"],
            InstructionsOf(Source, "S", "op_Inequality", "left, right"));
    }

    [Fact]
    public void GeneratedToStringAndCopy_FollowTheDeclaredMethods() => Inspect(Counter, static reader =>
        Assert.Equal(
            [
                ("ToString", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual, "CompilerGeneratedAttribute IsReadOnlyAttribute", ""),
                ("Copy", MethodAttributes.Public | MethodAttributes.HideBySig, "CompilerGeneratedAttribute IsReadOnlyAttribute", "Name, Count"),
                ("Copy$default", MethodAttributes.Public | MethodAttributes.HideBySig, "CompilerGeneratedAttribute IsReadOnlyAttribute", "Name, Count, $mask0"),
            ],
            FindType(reader, "Counter").GetMethods().Skip(5).Take(3).Select(reader.GetMethodDefinition).Select(method => (
                reader.GetString(method.Name),
                method.Attributes,
                AttributesOf(reader, method.GetCustomAttributes()),
                string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name)))))));

    [Fact]
    public void Overrides_AreVirtual_AndNothingIsGeneratedForThem() => Inspect(
        "struct S {\noverride func ToString(): String = \"\"\noverride func GetHashCode(): Int = 1\nfunc Get(): Int = 1 }\nfunc Main() { }",
        static reader =>
        {
            const MethodAttributes Method = MethodAttributes.Public | MethodAttributes.HideBySig;
            Assert.Equal(
                [
                    ("ToString", Method | MethodAttributes.Virtual, "IsReadOnlyAttribute"),
                    ("GetHashCode", Method | MethodAttributes.Virtual, "IsReadOnlyAttribute"),
                    ("Get", Method, "IsReadOnlyAttribute"),
                ],
                FindType(reader, "S").GetMethods().Select(reader.GetMethodDefinition)
                    .Select(method => (reader.GetString(method.Name), method.Attributes, AttributesOf(reader, method.GetCustomAttributes())))
                    .Where(static method => method.Item1 is "ToString" or "GetHashCode" or "Get"));
        });

    private const string ReadOnlyMarks = """
        struct Counter(var Count: Int, let Name: String = "") {
            func Get(plus: Int = 0): Int = Count + plus
            mutating func Add(n: Int = 1) { Count += n }
            override func ToString(): String = Name
        }
        struct Point(let X: Int) { func Sum(n: Int): Int = X + n }
        struct Changed(let X: Int) { mutating func Clear() { self = Changed(0) } }
        struct Assigned(let X: Int, var Y: Int)
        struct Empty
        func Main() { }
        """;

    // Rule 4.5 and runtime semantics 11.4 and 10.10.
    [Fact]
    public void InstanceMembersThatDoNotChangeTheStruct_AreMarkedReadOnly() => Inspect(ReadOnlyMarks, static reader =>
    {
        var methods = FindType(reader, "Counter").GetMethods().Select(reader.GetMethodDefinition)
            .ToLookup(method => AttributesOf(reader, method.GetCustomAttributes()).Contains("IsReadOnlyAttribute", StringComparison.Ordinal), method => reader.GetString(method.Name));

        Assert.Equal(
            ["get_Count", "get_Name", "Get", "Get$default", "ToString", "Copy", "Copy$default", "Equals", "Equals", "GetHashCode"],
            methods[true]);
        Assert.Equal(
            [".ctor", "init$default", ".ctor", "set_Count", "Add", "Add$default", "op_Equality", "op_Inequality"],
            methods[false]);
    });

    [Theory]
    [InlineData("Counter", "")]
    [InlineData("Point", "IsReadOnlyAttribute")]
    [InlineData("Changed", "")]
    [InlineData("Assigned", "")]
    [InlineData("Empty", "IsReadOnlyAttribute")]
    [InlineData("Program", "")]
    public void StructThatNothingChanges_IsMarkedReadOnly(string type, string attributes) => Inspect(ReadOnlyMarks, reader =>
        Assert.Equal(attributes, AttributesOf(reader, FindType(reader, type).GetCustomAttributes())));

    private const string Bodies = """
        struct Quiet(let A: Int) {
            let B: Int = 1
            var Computed: Int
                get() = A
                set(v) { Print(v) }
            var Fixed: Int = 2
                set(v) { Print(field) }
        }
        struct Loud(let A: Int) {
            var Custom: Int
                get() = A
                mutating set(v) { self = Loud(v) }
        }
        struct Stored(let A: Int) {
            private var B: Int = 1
        }
        func Main() { }
        """;

    /// <summary>
    /// Every field of a <c>readonly struct</c> is <c>initonly</c>, also that of a <c>var</c> (rule 4.5).
    /// </summary>
    [Theory]
    [InlineData("Quiet", true, "A, B, Fixed")]
    [InlineData("Loud", false, "A")]
    [InlineData("Stored", false, "A")]
    public void StructWithABody_IsReadOnly_WithoutAMutatingSetter(string name, bool isReadOnly, string readOnlyFields) => Inspect(Bodies, reader =>
    {
        var type = FindType(reader, name);

        Assert.Equal(isReadOnly ? "IsReadOnlyAttribute" : "", AttributesOf(reader, type.GetCustomAttributes()));
        Assert.Equal(
            readOnlyFields.Split(", ").Select(static property => $"<{property}>k__BackingField"),
            type.GetFields().Select(reader.GetFieldDefinition)
                .Where(static field => field.Attributes.HasFlag(FieldAttributes.InitOnly))
                .Select(field => reader.GetString(field.Name)));
    });

    // Runtime semantics 11.4.
    [Theory]
    [InlineData("Quiet", "get_A, get_B, get_Computed, set_Computed, get_Fixed, set_Fixed", "")]
    [InlineData("Loud", "get_A, get_Custom", "set_Custom")]
    [InlineData("Stored", "get_A, get_B", "set_B")]
    public void Accessor_IsMarkedReadOnly_UnlessItIsAMutatingSetter(string name, string marked, string others) => Inspect(Bodies, reader =>
    {
        var accessors = FindType(reader, name).GetMethods().Select(reader.GetMethodDefinition)
            .Where(method => reader.GetString(method.Name) is ['g' or 's', 'e', 't', '_', ..])
            .ToLookup(
                method => AttributesOf(reader, method.GetCustomAttributes()).Contains("IsReadOnlyAttribute", StringComparison.Ordinal),
                method => reader.GetString(method.Name));

        Assert.Equal((marked, others), (string.Join(", ", accessors[true]), string.Join(", ", accessors[false])));
    });

    [Fact]
    public void GeneratedMembers_UseTheStoredProperties_AndOnlyTheTextTheirGetters()
    {
        const string Source = """
            struct S(let A: Int) {
                var B: Int = 1
                    get() = field * 2
                var C: Int
                    get() = 3
            }
            func Main() { }
            """;

        var text = InstructionsOf(Source, "S", "ToString", "");
        ILReader.AssertInOrder(text, "ldfld <A>k__BackingField", "call get_B");
        Assert.DoesNotContain("call get_C", text);
        foreach (var (method, parameters) in new[] { ("Equals", "other"), ("GetHashCode", "") })
        {
            var instructions = InstructionsOf(Source, "S", method, parameters);
            ILReader.AssertInOrder(instructions, "ldfld <A>k__BackingField", "ldfld <B>k__BackingField");
            Assert.DoesNotContain(instructions, static instruction => instruction.StartsWith("call get_", StringComparison.Ordinal));
        }
    }

    private const string Constructors = """
        struct S(let A: Int) {
            var B: Int = 2
            init { B += A }
            init(a: Int, b: Int) : self(a) { B = b }
            init(flag: Bool) : self(1, flag ? 2 : 3) { }
        }
        func Main() { }
        """;

    /// <summary>
    /// The initializers run in the constructor that does not delegate. Another one calls it on the
    /// address of the struct, which is pushed after an argument that branches (runtime semantics 11.5).
    /// </summary>
    [Theory]
    [InlineData(
        "A",
        "ldarg.0", "ldarg.1", "stfld <A>k__BackingField", "ldarg.0", "ldc.i4.2", "stfld <B>k__BackingField",
        "ldarg.0", "ldarg.0", "ldfld <B>k__BackingField", "ldarg.0", "ldfld <A>k__BackingField", "add", "stfld <B>k__BackingField", "ret")]
    [InlineData("a, b", "ldarg.0", "ldarg.1", "call .ctor(A)", "ldarg.0", "ldarg.2", "stfld <B>k__BackingField", "ret")]
    [InlineData("flag", "ldarg.1", "brfalse label", "ldc.i4.2", "br label", "ldc.i4.3", "stloc.0", "ldarg.0", "ldc.i4.1", "ldloc.0", "call .ctor(a, b)", "ret")]
    public void Constructor_InitializesTheStruct_OrCallsAnotherOnItsAddress(string parameters, params string[] expected)
        => Assert.Equal(expected, InstructionsOf(Constructors, "S", ".ctor", parameters));

    [Fact]
    public void StructWithOnlyAConstructorInItsBody_HasNoOther() => Inspect(
        "struct S {\nlet A: Int\ninit(a: Int) { A = a } }\nfunc Main() { }",
        static reader => Assert.Equal(
            ["a"],
            FindType(reader, "S").GetMethods().Select(reader.GetMethodDefinition)
                .Where(method => reader.GetString(method.Name) == ".ctor")
                .Select(method => string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name))))));

    [Theory]
    [InlineData("private let X: Int, let Y: Int", MethodAttributes.Private)]
    [InlineData("internal let X: Int, let Y: Int", MethodAttributes.Assembly)]
    [InlineData("let X: Int, let Y: Int", MethodAttributes.Public)]
    public void Copy_AndItsStub_AreAsVisibleAsTheLeastVisibleProperty(string parameters, MethodAttributes accessibility) => Inspect(
        $"public struct S({parameters})\nfunc Main() {{ }}",
        reader => Assert.Equal(
            [("Copy", accessibility), ("Copy$default", accessibility)],
            FindType(reader, "S").GetMethods().Select(reader.GetMethodDefinition)
                .Select(method => (Name: reader.GetString(method.Name), method.Attributes & MethodAttributes.MemberAccessMask))
                .Where(static method => method.Name.StartsWith("Copy", StringComparison.Ordinal))));

    [Fact]
    public void MembersOfAStructOfASilkLibrary_RunOnTheVariableItself_WithoutACopy()
    {
        using var library = new SilkLibrary("Shapes", """
            namespace Shapes
            public struct Counter(var N: Int) {
                mutating func Up() { N += 1 }
                func Get(): Int = N
            }
            func Main() { }
            """);

        Assert.Equal(
            [
                "ldarga.s 0", "call Counter::Get", "pop", "ldarga.s 0", "call Counter::get_N", "stloc.0",
                "ldarg.0", "stloc.1", "ldloca.s 1", "call Counter::Up", "ldloca.s 1", "ldc.i4.5", "call Counter::set_N", "ret",
            ],
            ILReader.Instructions(
                "import Shapes\nfunc F(p: Counter) { p.Get(); let n = p.N; var v = p; v.Up(); v.N = 5 }\nfunc Main() { }", "F", library.Options));
    }

    private const string Copied = "struct S(let N: Int, var T: String, unused: Int)\nstruct Empty\nfunc F(s: S) { s.Copy(T: \"a\") }\nfunc Main() { }";

    [Fact]
    public void Copy_CreatesTheCopyWithAConstructorThatStartsFromTheStruct()
    {
        Assert.Equal(["ldarg.0", "ldarg.1", "ldarg.2", "newobj .ctor(source, N, T)", "ret"], InstructionsOf(Copied, "S", "Copy", "N, T"));
        Assert.Equal(
            [
                "ldarg.0", "ldarg.1", "ldobj S", "stobj S",
                "ldarg.0", "ldarg.2", "stfld <N>k__BackingField", "ldarg.0", "ldarg.3", "stfld <T>k__BackingField", "ret",
            ],
            InstructionsOf(Copied, "S", ".ctor", "source, N, T"));
        Assert.Equal(["ldarg.0", "ldobj Empty", "ret"], InstructionsOf(Copied, "Empty", "Copy", ""));
    }

    [Fact]
    public void StubOfCopy_ReadsEachOmittedPropertyFromTheStruct()
    {
        Assert.Equal(["ldarga.s 0", "ldc.i4.0", "ldstr \"a\"", "ldc.i4.1", "call Copy$default", "pop", "ret"], ILReader.Instructions(Copied, "F"));
        Assert.Equal(
            [
                "ldarg.3", "ldc.i4.1", "and", "brfalse label", "ldarg.0", "ldfld <N>k__BackingField", "starg.s 1",
                "ldarg.3", "ldc.i4.2", "and", "brfalse label", "ldarg.0", "ldfld <T>k__BackingField", "starg.s 2",
                "ldarg.0", "ldarg.1", "ldarg.2", "call Copy", "ret",
            ],
            ILReader.Instructions(Copied, "Copy$default"));
    }

    [Fact]
    public void CopyConstructor_TakesTheStructAsAnInParameter() => Inspect(Copied, static reader =>
    {
        var constructor = FindType(reader, "S").GetMethods().Select(reader.GetMethodDefinition).Single(static method => (method.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Private);
        Assert.Equal(
            [("source", ParameterAttributes.In), ("N", ParameterAttributes.None), ("T", ParameterAttributes.None)],
            constructor.GetParameters().Select(reader.GetParameter).Select(parameter => (reader.GetString(parameter.Name), parameter.Attributes)));

        var signature = reader.GetBlobReader(constructor.Signature);
        Assert.True(signature.ReadSignatureHeader().IsInstance);
        Assert.Equal(3, signature.ReadCompressedInteger());
        Assert.Equal(SignatureTypeCode.Void, signature.ReadSignatureTypeCode());
        Assert.Equal(SignatureTypeCode.RequiredModifier, signature.ReadSignatureTypeCode());
        Assert.Equal("InAttribute", reader.GetString(reader.GetTypeReference((TypeReferenceHandle)signature.ReadTypeHandle()).Name));
        Assert.Equal(SignatureTypeCode.ByReference, signature.ReadSignatureTypeCode());
    });

    [Fact]
    public void ToString_OfAStructInAPlace_IsCalledOnItsAddress_WithoutBoxing()
        => Assert.Equal(["ldarga.s 0", "call ToString", "call Console::WriteLine", "ret"],
            ILReader.Instructions("struct S(let N: Int)\nfunc F(s: S) { Print(s) }\nfunc Main() { }", "F"));

    /// <summary>Only the runtime boxes the struct, for the body that the interface has. A struct that can change is copied.</summary>
    [Theory]
    [InlineData("let", new string[0], "ldarga.s 0")]
    [InlineData("var", new[] { "ldarg.0", "stloc.0" }, "ldloca.s 0")]
    public void Text_OfAFormattableStruct_IsACallOnAnAddress_WithoutBoxing(string kind, string[] copy, string address)
        => Assert.Equal(
            [
                .. copy, address, "ldnull", "call CultureInfo::get_InvariantCulture", "constrained. S", "callvirt IFormattable::ToString",
                "dup", "brtrue label", "pop", "ldstr \"\"", "call Console::WriteLine", "ret",
            ],
            ILReader.Instructions(
                $"struct S({kind} N: Int) : IFormatsItself\nfunc F(s: S) {{ Print(s) }}\nfunc Main() {{ }}", "F", TestReferences.WithLibrary));

    [Theory]
    [InlineData("ToString")]
    [InlineData("Copy")]
    [InlineData("Copy$default")]
    public void GeneratedMethods_DoNotBoxPrimitivesStringsAndStructs(string method)
        => Assert.DoesNotContain(
            InstructionsOf("struct S(let N: Int, let D: Double, let B: Bool, let T: String, let I: Inner)\nstruct Inner\nfunc Main() { }",
                "S", method, method switch { "ToString" => "", "Copy" => "N, D, B, T, I", _ => "N, D, B, T, I, $mask0" }),
            static instruction => instruction.StartsWith("box", StringComparison.Ordinal));

    [Fact]
    public void Comparison_OfStructs_DoesNotBox()
    {
        var instructions = ILReader.Instructions("struct S(let N: Int)\nfunc F(a: S, b: S): Bool = a == b || a.Equals(b)\nfunc Main() { }", "F");

        ILReader.AssertInOrder(instructions, "callvirt EqualityComparer<S>::Equals", "call Equals(other)");
        Assert.DoesNotContain("box S", instructions);
    }
}
