using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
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
            TypeAttributes.NotPublic | TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            type.Attributes);
        var baseType = reader.GetTypeReference((TypeReferenceHandle)type.BaseType);
        Assert.Equal(("System", "Object"), (reader.GetString(baseType.Namespace), reader.GetString(baseType.Name)));
        Assert.Empty(type.GetInterfaceImplementations());
        Assert.Equal("", AttributesOf(reader, type.GetCustomAttributes()));
    });

    [Fact]
    public void NestedType_IsInTheTypeThatDeclaresIt_AndHasNoNamespace()
    {
        const TypeAttributes Class = TypeAttributes.AutoLayout | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit;
        const TypeAttributes Struct = TypeAttributes.SequentialLayout | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit;
        const string Source = """
            namespace A.B
            class Outer { class Inner { struct Deep }
            struct Value }
            class After { class Inner }
            func Main() { }
            """;
        Inspect(Source, static reader => Assert.Equal(
            [
                ("A.B", "Outer", null, TypeAttributes.NotPublic | Class),
                ("", "Inner", "Outer", TypeAttributes.NestedPublic | Class),
                ("", "Deep", "Inner", TypeAttributes.NestedPublic | Struct),
                ("", "Value", "Outer", TypeAttributes.NestedPublic | Struct),
                ("A.B", "After", null, TypeAttributes.NotPublic | Class),
                ("", "Inner", "After", TypeAttributes.NestedPublic | Class),
            ],
            reader.TypeDefinitions.Skip(2).Select(reader.GetTypeDefinition).Select(type => (
                reader.GetString(type.Namespace),
                reader.GetString(type.Name),
                type.GetDeclaringType() is { IsNil: false } outer ? reader.GetString(reader.GetTypeDefinition(outer).Name) : null,
                type.Attributes))));
    }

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

    private const string Span = """
        class Span {
            let Low: Int = 1
            var High: Int
            init { High = Low }
            init(high: Int) { High = high }
            init(low: Long, high: Int = 2) {
                if high > 3 { return }
                self.High = high
                return
            }
            init(text: String = "") { Show() }
            func Show() { }
        }
        class Empty { init { } }
        class Full(let N: Int = 1) { init { } }
        func Main() { }
        """;

    /// <summary>
    /// What fills in the defaults of a constructor follows it. .NET sees a constructor without
    /// parameters only beside a primary one (rule 10.5.3), or when a class has no other constructor.
    /// </summary>
    [Theory]
    [InlineData("Span", ".ctor(high)", ".ctor(low, high)", "init$default(low, high, $mask0)", ".ctor(text)", "init$default(text, $mask0)")]
    [InlineData("Empty", ".ctor()")]
    [InlineData("Full", ".ctor(N)", "init$default(N, $mask0)", ".ctor()")]
    public void EachConstructor_IsAMethod_FollowedByItsDefaults(string type, params string[] expected) => Inspect(Span, reader =>
        Assert.Equal(expected, FindType(reader, type).GetMethods()
            .Select(reader.GetMethodDefinition)
            .Where(method => reader.GetString(method.Name) is ".ctor" or "init$default")
            .Select(method =>
            {
                Assert.Equal(MethodAttributes.Public, method.Attributes & MethodAttributes.MemberAccessMask);
                var parameters = method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name));
                return $"{reader.GetString(method.Name)}({string.Join(", ", parameters)})";
            })));

    /// <summary>
    /// Each constructor calls that of the base class and runs the initializers before its own code.
    /// </summary>
    [Theory]
    [InlineData("high", "ldarg.0", "ldarg.1", "callvirt set_High", "ret")]
    [InlineData("low, high", "ldarg.2", "ldc.i4.3", "ble label", "ret", "ldarg.0", "ldarg.2", "callvirt set_High", "ret")]
    [InlineData("text", "ldarg.0", "callvirt Show", "ret")]
    public void Constructor_RunsTheInitializersAndThenItsBody(string parameters, params string[] body)
        => Assert.Equal(
            [
                "ldarg.0", "call Object::.ctor", "ldarg.0", "ldc.i4.1", "stfld <Low>k__BackingField",
                "ldarg.0", "ldarg.0", "callvirt get_Low", "callvirt set_High", .. body,
            ],
            InstructionsOf(Span, "Span", ".ctor", parameters));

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

    /// <summary>
    /// The base constructor is called on the object once the properties are stored, and before the initializers run
    /// (rule 4.7.3).
    /// </summary>
    [Theory]
    [InlineData("A", "ldarg.0", "ldarg.1", "call .ctor(N)")]
    [InlineData("M: A, N: 1", "ldarg.0", "ldc.i4.1", "ldarg.1", "call .ctor(N, M)")]
    [InlineData("A > 0 ? 1 : 2", "ldarg.0", "ldarg.1", "ldc.i4.0", "ble label", "ldc.i4.1", "br label", "ldc.i4.2", "call .ctor(N)")]
    public void Constructor_CallsThatOfTheBaseClass_WithTheArgumentsInTheHeader(string arguments, params string[] call)
        => Assert.Equal(
            ["ldarg.0", "ldarg.1", "stfld <A>k__BackingField", .. call, "ldarg.0", "ldc.i4.2", "stfld <B>k__BackingField", "ret"],
            InstructionsOf(
                $$"""
                open class Base(let N: Int) { init(N: Int, M: Int) : self(N) { } }
                class C(let A: Int) : Base({{arguments}}) { let B: Int = 2 }
                func Main() { }
                """,
                "C",
                ".ctor",
                "A"));

    /// <summary>
    /// In a class without a primary constructor, each constructor that does not delegate calls the base constructor
    /// first, also where <c>super(...)</c> is left out, then runs the initializers, and then its own code (rule 4.7.3).
    /// </summary>
    [Theory]
    [InlineData("init(n: Int) : super(n) { B = n }", "ldarg.0", "ldarg.1", "call .ctor(N)")]
    [InlineData("init(n: Int) { B = n }", "ldarg.0", "call .ctor()")]
    public void ConstructorWithoutAPrimaryOne_CallsThatOfTheBaseClass_BeforeTheInitializers(string constructor, params string[] call)
        => Assert.Equal(
            [.. call, "ldarg.0", "ldc.i4.2", "stfld <A>k__BackingField", "ldarg.0", "ldarg.1", "stfld <B>k__BackingField", "ret"],
            InstructionsOf(
                $$"""
                open class Base { init(N: Int) { }; init() { } }
                class C : Base { let A: Int = 2; let B: Int; {{constructor}} }
                func Main() { }
                """,
                "C",
                ".ctor",
                "n"));

    /// <summary>
    /// What a class extends is in its TypeDef row, also when the base class comes after it, with the modifiers as flags
    /// (runtime semantics 10.13).
    /// </summary>
    [Fact]
    public void ClassWithABaseClass_ExtendsIt() => Inspect(
        "class C : B()\nabstract class B : A()\nopen class A\nclass D : System.IO.StringWriter()\nfunc Main() { }",
        static reader =>
        {
            var baseOfC = reader.GetTypeDefinition((TypeDefinitionHandle)FindType(reader, "C").BaseType);
            Assert.Equal("B", reader.GetString(baseOfC.Name));
            Assert.Equal("A", reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)baseOfC.BaseType).Name));
            Assert.Equal("StringWriter", reader.GetString(reader.GetTypeReference((TypeReferenceHandle)FindType(reader, "D").BaseType).Name));
            Assert.Equal(
                [TypeAttributes.Sealed, TypeAttributes.Abstract, default, TypeAttributes.Sealed],
                new[] { "C", "B", "A", "D" }.Select(name => FindType(reader, name).Attributes & (TypeAttributes.Sealed | TypeAttributes.Abstract)));
        });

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

    private const string Delegating = """
        class C(let A: Int = 1) {
            let B: Int = 2
            init { Show() }
            func Show() { }
            init() : self(3) { Show() }
            init(a: Int, b: Int, c: Int = a) : self(c) { return }
            init(s: String) : self(4, b: 5) { }
            init(flag: Bool) : self(c: if flag { 6 } else { 7 }, a: 8, b: 9) { }
        }
        func Main() { }
        """;

    /// <summary>
    /// A constructor that delegates only calls the other one, on the object that exists, and then runs its body.
    /// </summary>
    [Theory]
    [InlineData("", "ldarg.0", "ldc.i4.3", "call .ctor(A)", "ldarg.0", "callvirt Show", "ret")]
    [InlineData("a, b, c", "ldarg.0", "ldarg.3", "call .ctor(A)", "ret")]
    [InlineData("s", "ldarg.0", "ldc.i4.4", "stloc.0", "ldc.i4.5", "stloc.1", "ldloc.0", "ldloc.1", "ldloca.s 2", "ldc.i4.4", "call init$default(a, b, c, $mask0)", "ldloc.0", "ldloc.1", "ldloc.2", "call .ctor(a, b, c)", "ret")]
    public void DelegatingConstructor_CallsTheOther_WithoutRunningTheInitializers(string parameters, params string[] expected)
        => Assert.Equal(expected, InstructionsOf(Delegating, "C", ".ctor", parameters));

    /// <summary>
    /// .NET sees no constructor without parameters beside the one that the class declares (rule 10.5.3).
    /// </summary>
    [Fact]
    public void ConstructorWithoutParameters_TakesThePlaceOfTheGeneratedOne() => Inspect(Delegating, static reader =>
        Assert.Equal(
            [("A", 0), ("", 0), ("a, b, c", 0), ("s", 0), ("flag", 0)],
            FindType(reader, "C").GetMethods().Select(reader.GetMethodDefinition)
                .Where(method => reader.GetString(method.Name) == ".ctor")
                .Select(method => (
                    string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name))),
                    method.GetCustomAttributes().Count))));

    [Fact]
    public void PropertyOfTheBody_IsADotNetProperty_WithTheFieldAndSetterThatItNeeds() => Inspect(
        """
        class C(let P: Int) {
            var Stored: Int = 0
            let Fixed: Int = 1
                get() = field + 1
            var Computed: Int
                get() = 1
            var Custom: Int
                set(v) { }
                get() = P
            var Checked: Int = 0
                set(v) { field = v }
        }
        func Main() { }
        """,
        static reader =>
        {
            const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
            const string Generated = "CompilerGeneratedAttribute";
            var type = FindType(reader, "C");
            Assert.Equal(
                [("P", "get_P", ""), ("Stored", "get_Stored", "set_Stored"), ("Fixed", "get_Fixed", ""), ("Computed", "get_Computed", ""),
                    ("Custom", "get_Custom", "set_Custom"), ("Checked", "get_Checked", "set_Checked")],
                type.GetProperties().Select(reader.GetPropertyDefinition).Select(property => (
                    reader.GetString(property.Name), NameOf(property.GetAccessors().Getter), NameOf(property.GetAccessors().Setter))));
            Assert.Equal(
                [("<P>k__BackingField", true, Generated), ("<Stored>k__BackingField", false, Generated), ("<Fixed>k__BackingField", true, Generated),
                    ("<Checked>k__BackingField", false, Generated)],
                type.GetFields().Select(reader.GetFieldDefinition).Select(field => (
                    reader.GetString(field.Name), field.Attributes.HasFlag(FieldAttributes.InitOnly), AttributesOf(reader, field.GetCustomAttributes()))));
            Assert.All(type.GetFields().Select(reader.GetFieldDefinition), static field => Assert.True(field.Attributes.HasFlag(FieldAttributes.Private)));
            Assert.Equal(
                [("get_P", Accessor, Generated, ""), ("get_Stored", Accessor, Generated, ""), ("set_Stored", Accessor, Generated, "value"),
                    ("get_Fixed", Accessor, "", ""), ("get_Computed", Accessor, "", ""), ("get_Custom", Accessor, "", ""), ("set_Custom", Accessor, "", "value"),
                    ("get_Checked", Accessor, Generated, ""), ("set_Checked", Accessor, "", "value")],
                type.GetMethods().Select(reader.GetMethodDefinition).Skip(1).Select(method => (
                    reader.GetString(method.Name),
                    method.Attributes,
                    AttributesOf(reader, method.GetCustomAttributes()),
                    string.Join(", ", method.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name))))));

            string NameOf(MethodDefinitionHandle accessor) => accessor.IsNil ? "" : reader.GetString(reader.GetMethodDefinition(accessor).Name);
        });

    [Fact]
    public void Constructor_StoresTheInitializers_AfterThatOfObject_WithoutTheSetter()
        => Assert.Equal(
            [
                "ldarg.0", "ldarg.1", "stfld <A>k__BackingField", "ldarg.0", "call Object::.ctor",
                "ldarg.0", "ldarg.2", "stfld <B>k__BackingField", "ldarg.0", "ldarg.0", "callvirt get_A", "stfld <D>k__BackingField", "ret",
            ],
            InstructionsOf("class C(let A: Int, b: Int) {\nvar B: Int = b set(v) { }\nlet D: Int = A\n}\nfunc Main() { }", "C", ".ctor", "A, b"));

    [Fact]
    public void Field_IsUsedInPlace()
        => Assert.Equal(
            [
                "ldarg.0", "ldflda <P>k__BackingField", "ldarg.0", "ldflda <P>k__BackingField", "call get_N", "ldc.i4.1", "add",
                "call set_N", "ldarg.0", "ldfld <P>k__BackingField", "ret",
            ],
            InstructionsOf("struct S(var N: Int)\nclass C { var P: S = S(1) get() { field.N += 1; return field }\nvar Q: Int get() = 0 }\nfunc Main() { }", "C", "get_P", ""));

    /// <summary>
    /// The name of a property in its own accessor means the property, so only <c>field</c> is stored directly.
    /// </summary>
    [Fact]
    public void NameOfThePropertyInItsSetter_CallsTheSetter()
    {
        var instructions = InstructionsOf(
            "class C { var P: Int = 0 set(v) { if v > 10 { P = 10 } else { field = v } } }\nfunc Main() { }", "C", "set_P", "value");

        ILReader.AssertContainsRun(instructions, "ldarg.0", "ldc.i4.s 10", "callvirt set_P");
        ILReader.AssertContainsRun(instructions, "ldarg.0", "ldarg.1", "stfld <P>k__BackingField");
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

    /// <summary>
    /// A use of <c>super</c> runs the member that it names, so it is no virtual call (runtime semantics 10.3). The
    /// defaults of a method that can be overridden are computed by its <c>F$default</c>, and those of another one by its stub.
    /// </summary>
    [Theory]
    [InlineData("Call", "ldarg.0", "call Base", "ret")]
    [InlineData("Text", "ldarg.0", "call Object::ToString", "dup", "brtrue label", "pop", "ldstr \"A value expected to be non-null was null.\"", "newobj NullReferenceException::.ctor", "throw", "ret")]
    [InlineData("Read", "ldarg.0", "call get_A", "ret")]
    [InlineData("Add", "ldarg.0", "ldarg.0", "call get_A", "ldc.i4.1", "add", "call set_A", "ret")]
    [InlineData("Late", "ldarg.0", "ldloca.s 0", "ldc.i4.1", "call F$default", "ldarg.0", "ldloc.0", "call F", "ret")]
    [InlineData("Plain", "ldarg.0", "ldc.i4.0", "ldc.i4.1", "call G$default", "ret")]
    public void MembersOfSuper_AreNotCalledVirtually(string method, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions(
            """
            open class B(open var A: Int) {
                open func Base(): Int = 1
                open func F(n: Int = 1): Int = n
                func G(n: Int = 1): Int = n
            }
            class C() : B(1) {
                func Call(): Int = super.Base()
                func Text(): String = super.ToString()
                func Read(): Int = super.A
                func Add() { super.A += 1 }
                func Late(): Int = super.F()
                func Plain(): Int = super.G()
            }
            func Main() { }
            """, method));

    /// <summary>
    /// The object, and the value of an increment that is used, are held in locals, so nothing is
    /// evaluated or read twice (rule 6.9.5).
    /// </summary>
    [Theory]
    [InlineData("Assign", "call Get", "ldarg.0", "callvirt set_A", "ret")]
    [InlineData("Add", "call Get", "stloc.0", "ldloc.0", "ldloc.0", "callvirt get_A", "ldarg.0", "add", "callvirt set_A", "ret")]
    [InlineData("Step", "call Get", "stloc.0", "ldloc.0", "ldloc.0", "callvirt get_A", "ldc.i4.1", "add", "callvirt set_A", "ret")]
    [InlineData(
        "Old",
        "call Get", "stloc.0", "ldloc.0", "callvirt get_A", "stloc.1", "ldloc.0", "ldloc.1", "ldc.i4.1", "add", "callvirt set_A", "ldloc.1", "ret")]
    [InlineData(
        "New",
        "call Get", "stloc.0", "ldloc.0", "callvirt get_A", "ldc.i4.1", "add", "stloc.1", "ldloc.0", "ldloc.1", "callvirt set_A", "ldloc.1", "ret")]
    public void AssignmentOfAProperty_EvaluatesTheObjectOnce_AndCallsEachAccessorOnce(string method, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions("""
            class C(var A: Int)
            func Get(): C = C(1)
            func Assign(n: Int) { Get().A = n }
            func Add(n: Int) { Get().A += n }
            func Step() { Get().A++ }
            func Old(): Int = Get().A++
            func New(): Int = ++Get().A
            func Main() { }
            """, method));

    /// <summary>
    /// A struct in a property is changed in a copy, which the setter stores once. An increment that is
    /// used yields its value after that (rules 4.4.2 and 6.9.5).
    /// </summary>
    [Theory]
    [InlineData("Assign", "ldc.i4.5", "call set_N", "ldarg.0", "ldloc.0", "callvirt set_P", "ret")]
    [InlineData("Step", "ldloca.s 0", "call get_N", "ldc.i4.1", "add", "call set_N", "ldarg.0", "ldloc.0", "callvirt set_P", "ret")]
    [InlineData(
        "Old",
        "call get_N", "stloc.1", "ldloca.s 0", "ldloc.1", "ldc.i4.1", "add", "call set_N", "ldarg.0", "ldloc.0", "callvirt set_P", "ldloc.1", "ret")]
    [InlineData(
        "New",
        "call get_N", "ldc.i4.1", "add", "stloc.1", "ldloca.s 0", "ldloc.1", "call set_N", "ldarg.0", "ldloc.0", "callvirt set_P", "ldloc.1", "ret")]
    public void StructInAProperty_ChangesInACopyThatIsStoredBackOnce(string method, params string[] expected)
        => Assert.Equal(["ldarg.0", "callvirt get_P", "stloc.0", "ldloca.s 0", .. expected], ILReader.Instructions("""
            struct S(var N: Int)
            class C(var P: S)
            func Assign(c: C) { c.P.N = 5 }
            func Step(c: C) { c.P.N++ }
            func Old(c: C): Int = c.P.N++
            func New(c: C): Int = ++c.P.N
            func Main() { }
            """, method));

    /// <summary>
    /// The object that the struct holds changes, not the struct, so nothing is stored back, although both
    /// properties on the way have setters.
    /// </summary>
    [Fact]
    public void ObjectInAStructInAProperty_ChangesWithoutStoringTheStructBack()
    {
        var instructions = ILReader.Instructions("""
            class C(var N: Int)
            struct P(var C: C)
            class A(var P: P)
            func F(a: A) { a.P.C.N = 5 }
            func Main() { }
            """, "F");

        Assert.Contains("callvirt set_N", instructions);
        Assert.DoesNotContain(
            instructions,
            static instruction => instruction.EndsWith("set_C", StringComparison.Ordinal) || instruction.EndsWith("set_P", StringComparison.Ordinal));
    }

    /// <summary>
    /// A .NET setter that is marked <c>readonly</c> does not change its struct, so the property that
    /// holds the struct needs no setter (rule 4.4).
    /// </summary>
    [Theory]
    [InlineData("Place")]
    [InlineData("FixedPlace")]
    public void ReadOnlySetterOfAStructInAProperty_StoresNoCopyBack(string property)
        => Assert.Equal(
            ["newobj Traced::.ctor", $"callvirt Traced::get_{property}", "stloc.0", "ldloca.s 0", "ldc.i4.5", "call Spot::set_Last", "ret"],
            ILReader.Instructions($"func Main() {{ Traced().{property}.Last = 5 }}", options: TestReferences.WithLibrary));

    [Theory]
    [InlineData("Same", "ldarg.0", "ldarg.1", "ceq", "ret")]
    [InlineData("Equal", "call EqualityComparer<C>::get_Default", "ldarg.0", "ldarg.1", "callvirt EqualityComparer<C>::Equals", "ret")]
    [InlineData("EqualAny", "call EqualityComparer<Object>::get_Default", "ldarg.0", "ldarg.1", "callvirt EqualityComparer<Object>::Equals", "ret")]
    [InlineData("Held", "ldarg.0", "ret")]
    [InlineData("Text", "ldarg.0", "callvirt Object::ToString", "dup", "brtrue label", "pop", "ldstr \"A value expected to be non-null was null.\"", "newobj NullReferenceException::.ctor", "throw", "ret")]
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

    /// <summary>
    /// Which slot a method has, and who can override it (runtime semantics 10.13).
    /// </summary>
    [Fact]
    public void MethodOfAClass_IsVirtualOnlyWhereItIsOpenOrAnOverride()
    {
        const MethodAttributes Method = MethodAttributes.Public | MethodAttributes.HideBySig;
        const MethodAttributes Internal = MethodAttributes.Assembly | MethodAttributes.HideBySig;
        const MethodAttributes Open = MethodAttributes.Virtual | MethodAttributes.NewSlot;
        const MethodAttributes Strict = MethodAttributes.CheckAccessOnOverride;
        const string Source = """
            abstract class A {
                func Plain() { }
                final func Final() { }
                open func Open(n: Int = 1) { }
                abstract func Abstract()
                internal open func Inner() { }
                protected open func Hidden() { }
                abstract override func ToString(): String
            }
            class B : A() {
                override func Abstract() { }
                override func Inner() { }
                override func Hidden() { }
                final override func ToString(): String = ""
            }
            class C : D() { final override func Inner() { } }
            open class D { internal open func Inner() { } }
            func Main() { }
            """;
        Inspect(Source, static reader =>
        {
            Assert.Equal(
                [
                    ("Plain", Method),
                    ("Final", Method),
                    ("Open", Method | Open),
                    ("Open$default", Method | MethodAttributes.Static),
                    ("Abstract", Method | Open | MethodAttributes.Abstract),
                    ("Inner", Internal | Open | Strict),
                    ("Hidden", MethodAttributes.Family | MethodAttributes.HideBySig | Open),
                    ("ToString", Method | MethodAttributes.Virtual | MethodAttributes.Abstract),
                ],
                MethodsOf(reader, "A"));
            Assert.Equal(
                [
                    ("Abstract", Method | MethodAttributes.Virtual),
                    ("Inner", Internal | MethodAttributes.Virtual | Strict),
                    ("Hidden", MethodAttributes.Family | MethodAttributes.HideBySig | MethodAttributes.Virtual),
                    ("ToString", Method | MethodAttributes.Virtual | MethodAttributes.Final),
                ],
                MethodsOf(reader, "B"));
            Assert.Equal([("Inner", Internal | MethodAttributes.Virtual | MethodAttributes.Final)], MethodsOf(reader, "C"));
            Assert.Empty(reader.TypeDefinitions.SelectMany(type => reader.GetTypeDefinition(type).GetMethodImplementations()));
            AssertOnlyAbstractMethodsHaveNoBody(reader);
        });
    }

    /// <summary>
    /// The accessors have the flags of the property, except for a setter that an override adds, which overrides nothing
    /// (runtime semantics 10.13).
    /// </summary>
    [Fact]
    public void AccessorOfAClass_IsVirtualOnlyWhereItsPropertyIsOpenOrAnOverride()
    {
        const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        const MethodAttributes Protected = MethodAttributes.Family | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        const MethodAttributes Internal = MethodAttributes.Assembly | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        const MethodAttributes Open = MethodAttributes.Virtual | MethodAttributes.NewSlot;
        const MethodAttributes Strict = MethodAttributes.CheckAccessOnOverride;
        const string Source = """
            abstract class A(open let Header: Int) {
                var Plain: Int = 1
                open let Read: Int = 1
                open let Last: Int = 1
                open let Own: Int = 1
                abstract var Abstract: Int
                    protected set
                internal open var Inner: Int = 1
            }
            abstract class B(override let Header: Int) : A(1) {
                override var Read: Int = 1
                final override var Last: Int = 1
                final override var Own: Int = 1
                    private set
                override var Abstract: Int = 1
                final override var Inner: Int get() = 1 set(v) { }
            }
            func Main() { }
            """;
        Inspect(Source, static reader =>
        {
            Assert.Equal(
                [
                    ("get_Header", Accessor | Open),
                    ("get_Plain", Accessor),
                    ("set_Plain", Accessor),
                    ("get_Read", Accessor | Open),
                    ("get_Last", Accessor | Open),
                    ("get_Own", Accessor | Open),
                    ("get_Abstract", Accessor | Open | MethodAttributes.Abstract),
                    ("set_Abstract", Protected | Open | MethodAttributes.Abstract),
                    ("get_Inner", Internal | Open | Strict),
                    ("set_Inner", Internal | Open | Strict),
                ],
                MethodsOf(reader, "A"));
            Assert.Equal(
                [
                    ("get_Header", Accessor | MethodAttributes.Virtual),
                    ("get_Read", Accessor | MethodAttributes.Virtual),
                    ("set_Read", Accessor | Open),
                    ("get_Last", Accessor | MethodAttributes.Virtual | MethodAttributes.Final),
                    ("set_Last", Accessor),
                    ("get_Own", Accessor | MethodAttributes.Virtual | MethodAttributes.Final),
                    ("set_Own", MethodAttributes.Private | MethodAttributes.HideBySig | MethodAttributes.SpecialName),
                    ("get_Abstract", Accessor | MethodAttributes.Virtual),
                    ("set_Abstract", Protected | MethodAttributes.Virtual),
                    ("get_Inner", Internal | MethodAttributes.Virtual | MethodAttributes.Final),
                    ("set_Inner", Internal | MethodAttributes.Virtual | MethodAttributes.Final),
                ],
                MethodsOf(reader, "B"));
            Assert.Equal(
                ["<Header>k__BackingField", "<Plain>k__BackingField", "<Read>k__BackingField", "<Last>k__BackingField", "<Own>k__BackingField", "<Inner>k__BackingField"],
                FindType(reader, "A").GetFields().Select(field => reader.GetString(reader.GetFieldDefinition(field).Name)));
            AssertOnlyAbstractMethodsHaveNoBody(reader);

            // Like in C#, only an accessor that the compiler writes is marked.
            Assert.All(
                reader.MethodDefinitions.Select(reader.GetMethodDefinition).Where(static method => method.Attributes.HasFlag(MethodAttributes.Abstract)),
                method => Assert.Empty(method.GetCustomAttributes()));
        });
    }

    /// <summary>
    /// The first assignment in the constructor of a class that can be extended runs no override (rule 4.22.4).
    /// </summary>
    [Fact]
    public void FirstAssignmentOfAnOpenProperty_StoresInTheField()
        => Assert.Equal(
            ["ldarg.0", "call Object::.ctor", "ldarg.0", "ldc.i4.1", "stfld <X>k__BackingField", "ldarg.0", "ldc.i4.2", "callvirt set_X", "ret"],
            ILReader.Instructions("open class A { open var X: Int\ninit { X = 1; X = 2 } }\nfunc Main() { }", ".ctor"));

    /// <summary>
    /// An override with a more specific return type has a slot of its own, connected to the method that it overrides
    /// (runtime semantics 10.13).
    /// </summary>
    [Fact]
    public void OverrideWithAMoreSpecificReturnType_ImplementsTheOverriddenMethod()
    {
        const string Source = """
            class C : B() { final override func F(): C = self }
            open class B : A() { override func F(): B = self
            override func G(): A = self }
            open class A { open func F(): A = self
            open func G(): A = self }
            class Q : P() { override let X: B = B()
            override let Y: A = B() }
            open class P { open let X: A = A()
            open let Y: A = A() }
            func Main() { }
            """;
        Inspect(Source, static reader =>
        {
            const MethodAttributes Covariant = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual | MethodAttributes.NewSlot;
            Assert.Equal(
                [
                    ("C.F", "B.F", Covariant | MethodAttributes.Final),
                    ("B.F", "A.F", Covariant),
                    ("Q.get_X", "P.get_X", Covariant | MethodAttributes.SpecialName),
                ],
                from type in reader.TypeDefinitions
                from handle in reader.GetTypeDefinition(type).GetMethodImplementations()
                let row = reader.GetMethodImplementation(handle)
                select (NameOf(reader, row.MethodBody), NameOf(reader, row.MethodDeclaration), reader.GetMethodDefinition((MethodDefinitionHandle)row.MethodBody).Attributes));
            Assert.Equal(
                ["C.F", "B.F", "Q.get_X"],
                reader.MethodDefinitions
                    .Where(method => AttributesOf(reader, reader.GetMethodDefinition(method).GetCustomAttributes()).Contains("PreserveBaseOverridesAttribute"))
                    .Select(method => NameOf(reader, method)));
        });

        static string NameOf(MetadataReader reader, EntityHandle handle)
        {
            var method = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
            return $"{reader.GetString(reader.GetTypeDefinition(method.GetDeclaringType()).Name)}.{reader.GetString(method.Name)}";
        }
    }

    private const string OverriddenDefaults = """
        abstract class A {
            open func F(n: Int, s: String = "a", k: Int = n): Int = n
            protected abstract func G(n: Int = 1)
        }
        open class B : A() { override func F(m: Int, t: String, j: Int): Int = m
        override func G(m: Int) { } }
        class C : B() { final override func F(o: Int, u: String, i: Int): Int = o
        func Call(b: B): Int = b.F(3, i())
        func i(): String = "i" }
        func Main() { }
        """;

    /// <summary>
    /// The defaults of a method that can be overridden are computed by a static method, and an override has none, but
    /// the same optional parameters in .NET (runtime semantics 10.10).
    /// </summary>
    [Fact]
    public void DefaultsOfAMethodThatCanBeOverridden_AreComputedByAStaticMethodBesideItsFirstDeclaration()
        => Inspect(OverriddenDefaults, static reader =>
        {
            Assert.Equal(["F", "F$default", "G", "G$default"], NamesIn("A"));
            Assert.Equal(["F", "G"], NamesIn("B"));
            Assert.Equal(["F", "Call", "i"], NamesIn("C"));

            const MethodAttributes Static = MethodAttributes.Static | MethodAttributes.HideBySig;
            var stubs = reader.MethodDefinitions.Select(reader.GetMethodDefinition).Where(method => reader.GetString(method.Name).EndsWith("$default", StringComparison.Ordinal)).ToList();
            Assert.Equal([MethodAttributes.Public | Static, MethodAttributes.Family | Static], stubs.Select(static method => method.Attributes));
            Assert.All(stubs, method => Assert.Equal("CompilerGeneratedAttribute", AttributesOf(reader, method.GetCustomAttributes())));

            Assert.Equal(["n", "s = a", "k"], ParametersOf("A", "F"));
            Assert.Equal(["m", "t = a", "j"], ParametersOf("B", "F"));
            Assert.Equal(["o", "u = a", "i"], ParametersOf("C", "F"));
            Assert.Equal(["n = 1"], ParametersOf("A", "G"));
            Assert.Equal(["m = 1"], ParametersOf("B", "G"));
            Assert.Equal(["$self", "n", "s", "k", "$mask0"], ParametersOf("A", "F$default"));

            IEnumerable<string> NamesIn(string type)
                => FindType(reader, type).GetMethods().Select(handle => reader.GetString(reader.GetMethodDefinition(handle).Name)).Where(static name => name != ".ctor");

            IEnumerable<string> ParametersOf(string type, string method)
                => FindType(reader, type).GetMethods().Select(reader.GetMethodDefinition).Single(definition => reader.GetString(definition.Name) == method)
                    .GetParameters().Select(reader.GetParameter).Select(parameter => DescribeParameter(reader, parameter));
        });

    /// <summary>
    /// An override of a .NET method repeats its optional parameters, except for a default that is no constant in the metadata.
    /// A method that overrides one in an interface is not for C#. Neither has a static method, since the caller passes the
    /// constants itself (runtime semantics 10.10).
    /// </summary>
    [Fact]
    public void DefaultsOfAnOverriddenDotNetMethod_AreRepeated()
    {
        const string Source = """
            import System
            abstract class Tape : Recorder() {
                override func Record(time: Int, name: String, day: DayOfWeek, side: Char, speed: Double): String = name
                override func Pay(price: Decimal, day: DateTime): String = "$price"
                override func Note(text: String?, count: Int?, day: DayOfWeek?, size: Long?): String = "$text"
            }
            class Gauge(override let Level: Int, override var Unit: String) : IGauge { override func Raise(n: Int, why: String): Int = n }
            interface Raising : IGauge { override func Raise(n: Int, why: String): Int = n }
            func Main() { }
            func Use(tape: Tape, gauge: Gauge) { tape.Record(1, side: 'B'); gauge.Raise() }
            """;
        var image = ILReader.CompileToBytes(Source, options: TestReferences.WithLibrary);
        using var pe = new PEReader(new MemoryStream(image));
        var reader = pe.GetMetadataReader();

        Assert.Equal(["time = 30", "name = take", "day = 5", "side = A", "speed = 1.5"], ParametersOf("Tape", "Record"));
        Assert.Equal(["price", "day = null"], ParametersOf("Tape", "Pay"));
        Assert.Equal(["text = null", "count = null", "day = null", "size = 5"], ParametersOf("Tape", "Note"));
        Assert.Equal(["n = 5", "why = up"], ParametersOf("Gauge", "Raise"));
        Assert.All(FindType(reader, "Raising").GetMethods(), handle => Assert.All(
            reader.GetMethodDefinition(handle).GetParameters(), parameter => Assert.True(reader.GetParameter(parameter).GetDefaultValue().IsNil)));
        Assert.DoesNotContain(reader.MethodDefinitions, handle => reader.GetString(reader.GetMethodDefinition(handle).Name).EndsWith("$default", StringComparison.Ordinal));
        Assert.Equal(
            [
                "ldarg.0", "ldc.i4.1", "ldstr \"take\"", "ldc.i4.5", "ldc.i4.s 66", "ldc.r8 1.5", "callvirt Record", "pop",
                "ldarg.1", "ldc.i4.5", "ldstr \"up\"", "callvirt Raise", "pop", "ret",
            ],
            ILReader.Instructions(image, "Program", "Use", "tape, gauge"));

        IEnumerable<string> ParametersOf(string type, string method)
            => FindType(reader, type).GetMethods().Select(reader.GetMethodDefinition).Single(definition => reader.GetString(definition.Name) == method)
                .GetParameters().Select(reader.GetParameter).Select(parameter => DescribeParameter(reader, parameter));
    }

    [Fact]
    public void StaticDefaultMethod_OnlyStoresTheDefaults()
        => Assert.Equal(
            [
                "ldarg.s 4", "ldc.i4.2", "and", "brfalse label", "ldstr \"a\"", "stloc.0", "ldarg.2", "ldloc.0", "stobj String",
                "ldarg.s 4", "ldc.i4.4", "and", "brfalse label", "ldarg.1", "stloc.1", "ldarg.3", "ldloc.1", "stobj Int32",
                "ret",
            ],
            InstructionsOf(OverriddenDefaults, "A", "F$default", "$self, n, s, k, $mask0"));

    /// <summary>
    /// The object and the arguments are in locals, where the defaults are stored too, and the call runs the override.
    /// </summary>
    [Fact]
    public void CallThatOmitsAnArgumentOfAnOverride_ComputesTheDefaults_ThenCallsTheMethod()
        => Assert.Equal(
            [
                "ldarg.1", "stloc.0", "ldc.i4.3", "stloc.1", "ldarg.0", "callvirt i", "stloc.2",
                "ldloc.0", "ldloc.1", "ldloca.s 2", "ldloca.s 3", "ldc.i4.4", "call F$default",
                "ldloc.0", "ldloc.1", "ldloc.2", "ldloc.3", "callvirt F", "ret",
            ],
            InstructionsOf(OverriddenDefaults, "C", "Call", "b"));

    private static IEnumerable<(string, MethodAttributes)> MethodsOf(MetadataReader reader, string type)
        => FindType(reader, type).GetMethods().Select(reader.GetMethodDefinition)
            .Select(method => (reader.GetString(method.Name), method.Attributes))
            .Where(static method => method.Item1 != ".ctor");

    private static void AssertOnlyAbstractMethodsHaveNoBody(MetadataReader reader)
        => Assert.All(
            reader.MethodDefinitions.Select(reader.GetMethodDefinition),
            static method => Assert.Equal(method.Attributes.HasFlag(MethodAttributes.Abstract), method.RelativeVirtualAddress == 0));

    private static string DescribeParameter(MetadataReader reader, Parameter parameter)
    {
        var constant = parameter.GetDefaultValue();
        Assert.Equal(!constant.IsNil, parameter.Attributes.HasFlag(ParameterAttributes.Optional | ParameterAttributes.HasDefault));
        return reader.GetString(parameter.Name) + (constant.IsNil ? "" : $" = {reader.GetBlobReader(reader.GetConstant(constant).Value).ReadConstant(reader.GetConstant(constant).TypeCode) ?? "null"}");
    }
}
