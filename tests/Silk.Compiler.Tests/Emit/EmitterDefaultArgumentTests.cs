using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// A function with defaults gets a <c>$default</c> stub, which callers that omit
/// arguments go through.
/// </summary>
public sealed class EmitterDefaultArgumentTests
{
    private const string Greet = """
        func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

        """;

    [Fact]
    public void Stub_ComputesTheDefaultWhenItsBitIsSet_ThenCallsTheFunction()
    {
        var il = ILReader.Instructions(Greet + "func Main() { }", "Greet$default");

        Assert.Equal(
        [
            "ldarg.2", "ldc.i4.2", "and", "brfalse label",
            "ldstr \"Hello\"", "starg.s 1",
            "ldarg.0", "ldarg.1", "call Greet", "ret",
        ], il);
    }

    [Fact]
    public void Stub_ComputesDefaultsInParameterOrder()
    {
        var il = ILReader.Instructions("""
            func F(a: Int, b: Int = 10, c: Int = 20): Int = a + b + c
            func Main() { }
            """, "F$default");

        Assert.Equal(
        [
            "ldarg.3", "ldc.i4.2", "and", "brfalse label", "ldc.i4.s 10", "starg.s 1",
            "ldarg.3", "ldc.i4.4", "and", "brfalse label", "ldc.i4.s 20", "starg.s 2",
            "ldarg.0", "ldarg.1", "ldarg.2", "call F", "ret",
        ], il);
    }

    [Fact]
    public void CallOmittingATrailingDefault_PassesAZeroValueAndTheMask_ToTheStub()
    {
        var il = ILReader.Instructions(Greet + """
            func Main() {
                Greet("Alice")
            }
            """);

        Assert.Equal(["ldstr \"Alice\"", "ldnull", "ldc.i4.2", "call Greet$default", "pop", "ret"], il);
    }

    private const string OverloadsWithDefaults = """
        func Measure(value: Int, unit: String = "kg") { }
        func Measure(count: Long, unit: String = "pieces") { }

        """;

    [Fact]
    public void OverloadsWithDefaults_EachHaveTheirOwnStub_RightAfterThem()
    {
        var methods = ILReader.MethodSignatures(OverloadsWithDefaults + "func Main() { }");

        Assert.Equal(
        [
            "Measure(value, unit)",
            "Measure$default(value, unit, $mask0)",
            "Measure(count, unit)",
            "Measure$default(count, unit, $mask0)",
            "Main()",
        ], methods);
    }

    [Fact]
    public void CallOmittingADefault_OfAnOverload_CallsThatOverloadsStub()
    {
        var il = ILReader.Instructions(OverloadsWithDefaults + """
            func Main() {
                Measure(count: 2)
                Measure(value: 1)
            }
            """);

        Assert.Equal(
        [
            "ldc.i8 2", "ldnull", "ldc.i4.2", "call Measure$default(count, unit, $mask0)",
            "ldc.i4.1", "ldnull", "ldc.i4.2", "call Measure$default(value, unit, $mask0)",
            "ret",
        ], il);
    }

    [Fact]
    public void OverloadsWithDefaults_OfDifferentArity_EachHaveTheirOwnStub()
    {
        var methods = ILReader.MethodSignatures("""
            func Pad(width: Int = 1) { }
            func Pad(width: Int, fill: Int = 0) { }
            func Main() { }
            """);

        Assert.Equal(
        [
            "Pad(width)",
            "Pad$default(width, $mask0)",
            "Pad(width, fill)",
            "Pad$default(width, fill, $mask0)",
            "Main()",
        ], methods);
    }

    [Fact]
    public void CallTiedWithAnOverloadThatFillsADefault_CallsTheOverloadWithoutDefaults_Directly()
    {
        var il = ILReader.Instructions("""
            func Pad(width: Int, fill: Int = 0) { }
            func Pad(width: Int) { }
            func Main() {
                Pad(3)
            }
            """);

        Assert.Equal(["ldc.i4.3", "call Pad(width)", "ret"], il);
    }

    [Fact]
    public void CallPassingEveryArgument_CallsTheFunctionDirectly()
    {
        var il = ILReader.Instructions(Greet + """
            func Main() {
                Greet("Bob", greeting: "Hi")
            }
            """);

        Assert.Equal(["ldstr \"Bob\"", "ldstr \"Hi\"", "call Greet", "pop", "ret"], il);
    }

    [Fact]
    public void OmittedParameters_GetTheZeroValueOfTheirType()
    {
        var il = ILReader.Instructions("""
            func F(a: Int = 1, b: Long = 2, c: Float = 3.0f, d: Double = 4.0, e: Bool = true, f: Char = 'x', g: String = "s") { }
            func Main() {
                F()
            }
            """);

        Assert.Equal(
            ["ldc.i4.0", "ldc.i8 0", "ldc.r4 0", "ldc.r8 0", "ldc.i4.0", "ldc.i4.0", "ldnull", "ldc.i4.s 127", "call F$default", "ret"],
            il);
    }

    [Fact]
    public void OmittedIntegerParameters_GetTheZeroValueOfTheirWidth()
    {
        var il = ILReader.Instructions("""
            func F(a: Int8 = 1, b: Int16 = 2, c: UInt8 = 3, d: UInt16 = 4, e: UInt32 = 5, f: UInt64 = 6) { }
            func Main() {
                F()
            }
            """);

        Assert.Equal(
            ["ldc.i4.0", "ldc.i4.0", "ldc.i4.0", "ldc.i4.0", "ldc.i4.0", "ldc.i8 0", "ldc.i4.s 63", "call F$default", "ret"],
            il);
    }

    [Fact]
    public void ParametersPastThe32nd_UseASecondMask()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 33).Select(i => $"p{i}: Int"));
        var source = $$"""
            func F({{parameters}} = 7): Int = p32
            func Main() {
                F({{string.Join(", ", Enumerable.Range(0, 32))}})
            }
            """;

        Assert.Equal(
            ["ldarg.s 34", "ldc.i4.1", "and", "brfalse label", "ldc.i4.7", "starg.s 32"],
            ILReader.Instructions(source, "F$default").Take(6));
        Assert.Equal(
            ["ldc.i4.0", "ldc.i4.0", "ldc.i4.1", "call F$default"],
            ILReader.Instructions(source).Skip(32).Take(4));
    }

    [Fact]
    public void CallSkippingAMiddleDefault_PassesAZeroValueInItsPlace_AndMarksOnlyIt()
    {
        var il = ILReader.Instructions("""
            func F(a: Int, b: Int = 2, c: Int = 3): Int = a + b + c
            func Main() {
                F(1, c: 5)
            }
            """);

        Assert.Equal(["ldc.i4.1", "ldc.i4.0", "ldc.i4.5", "ldc.i4.2", "call F$default", "pop", "ret"], il);
    }

    [Fact]
    public void ReorderedCallSkippingDefaults_SpillsThenFillsTheGaps()
    {
        var il = ILReader.Instructions("""
            func F(a: Int, b: String = "b", c: Int = 3, d: Int = 4): Int = a + c + d
            func X(): Int = 1
            func Y(): Int = 2
            func Main() {
                F(d: X(), a: Y())
            }
            """);

        Assert.Equal(
            ["call X", "stloc.0", "call Y", "ldnull", "ldc.i4.0", "ldloc.0", "ldc.i4.6", "call F$default", "pop", "ret"],
            il);
    }

    [Fact]
    public void SkippedParameterPastThe32nd_IsMarkedInTheSecondMask()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 34).Select(i => $"p{i}: Int = {i}"));
        var source = $$"""
            func F({{parameters}}): Int = p33
            func Main() {
                F(p33: 9)
            }
            """;

        var call = ILReader.Instructions(source);
        Assert.Equal(["ldc.i4.s 9", "ldc.i4.m1", "ldc.i4.1", "call F$default"], call.Skip(33).Take(4));
    }

    [Fact]
    public void FunctionWithoutDefaults_HasNoStub()
    {
        Assert.DoesNotContain("F$default", MethodNames("func F(a: Int): Int = a\nfunc Main() { }"));
    }

    [Fact]
    public void Stub_FollowsItsFunction_AsAPublicStaticCompilerGeneratedMethod()
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(Greet + "func Main() { }")));
        var reader = pe.GetMetadataReader();

        Assert.Equal(["Greet", "Greet$default", "Main"], MethodNames(reader));

        var stub = reader.MethodDefinitions.Select(reader.GetMethodDefinition)
            .Single(method => reader.GetString(method.Name) == "Greet$default");
        Assert.Equal(
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            stub.Attributes);
        Assert.Equal(
            ["name", "greeting", "$mask0"],
            stub.GetParameters().Select(handle => reader.GetString(reader.GetParameter(handle).Name)));

        var attribute = reader.GetCustomAttribute(Assert.Single(stub.GetCustomAttributes()));
        var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
        var type = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
        Assert.Equal("System.Runtime.CompilerServices", reader.GetString(type.Namespace));
        Assert.Equal("CompilerGeneratedAttribute", reader.GetString(type.Name));
    }

    [Fact]
    public void LiteralDefaults_AreOptional_WithTheirValue_ForEveryPrimitiveType()
    {
        var parameters = Parameters("""
            func F(
                a: Int = -1, b: Long = 2L, c: Double = 0.5, d: Bool = true, e: Char = 'z', f: UInt8 = 255,
                g: Float = 1.5f, h: String = "s", i: Int8 = -8, j: Int16 = -16, k: UInt16 = 16, l: UInt32 = 32,
                m: UInt64 = 64, n: Double = -0.5, o: Float = -2.5f
            ) { }
            func Main() { }
            """, "F");

        Assert.All(parameters, parameter => Assert.Equal(ParameterAttributes.Optional | ParameterAttributes.HasDefault, parameter.Attributes));
        Assert.Equal(
            [-1, 2L, 0.5, true, 'z', (byte)255, 1.5f, "s", (sbyte)-8, (short)-16, (ushort)16, 32u, 64ul, -0.5, -2.5f],
            parameters.Select(static parameter => parameter.Constant));
    }

    [Fact]
    public void LiteralDefaultsConvertedToTheParameterType_AreConstantsOfThatType()
    {
        var parameters = Parameters("""
            func F(a: Long = 5, b: Double = 1.5f, c: Int = 'a', d: Double = 3, e: UInt8 = 0, f: Long = 'a') { }
            func Main() { }
            """, "F");

        Assert.Equal([5L, 1.5, 97, 3.0, (byte)0, 97L], parameters.Select(static parameter => parameter.Constant));
    }

    [Fact]
    public void NonLiteralDefaults_AndParametersWithoutDefaults_AreNotOptional()
    {
        var parameters = Parameters("""
            func G(): Int = 1
            func F(a: Int, b: Int = 1 + 2, c: String = "n${1}", d: Int = G(), e: Int = if true { 1 } else { 2 },
                f: String = "" + "q", g: String = "" + "", h: String = "${""}s", i: String = "${"r"}") { }
            func Main() { }
            """, "F");

        Assert.All(parameters, parameter =>
        {
            Assert.Equal(ParameterAttributes.None, parameter.Attributes);
            Assert.Null(parameter.Constant);
        });
    }

    [Fact]
    public void Stub_ComputesADefaultFromAnEarlierParameter()
    {
        var il = ILReader.Instructions("""
            func Box(width: Int, height: Int = width): Int = width * height
            func Main() { }
            """, "Box$default");

        Assert.Equal(
        [
            "ldarg.2", "ldc.i4.2", "and", "brfalse label", "ldarg.0", "starg.s 1",
            "ldarg.0", "ldarg.1", "call Box", "ret",
        ], il);
    }

    [Fact]
    public void Stub_ComputesADefaultFromAnEarlierDefault_AfterThatDefaultIsStored()
    {
        var il = ILReader.Instructions("""
            func F(a: Int, b: Int = a + 1, c: Int = b * 2): Int = c
            func Main() { }
            """, "F$default");

        Assert.Equal(
        [
            "ldarg.3", "ldc.i4.2", "and", "brfalse label", "ldarg.0", "ldc.i4.1", "add", "starg.s 1",
            "ldarg.3", "ldc.i4.4", "and", "brfalse label", "ldarg.1", "ldc.i4.2", "mul", "starg.s 2",
            "ldarg.0", "ldarg.1", "ldarg.2", "call F", "ret",
        ], il);
    }

    [Fact]
    public void DefaultsReferringToAParameter_AreNotOptional_EvenWhenConvertedLikeALiteral()
    {
        var parameters = Parameters("""
            func F(a: Int, b: Int = a, c: Long = a) { }
            func Main() { }
            """, "F");

        Assert.All(parameters, parameter =>
        {
            Assert.Equal(ParameterAttributes.None, parameter.Attributes);
            Assert.Null(parameter.Constant);
        });
    }

    [Fact]
    public void StubParameters_AreNotOptional()
    {
        var parameters = Parameters(Greet + "func Main() { }", "Greet$default");

        Assert.All(parameters, parameter =>
        {
            Assert.Equal(ParameterAttributes.None, parameter.Attributes);
            Assert.Null(parameter.Constant);
        });
    }

    /// <summary>
    /// Reads the Param rows of method <paramref name="methodName"/>, with each one's
    /// constant value, or <see langword="null"/> when it has none.
    /// </summary>
    private static List<(ParameterAttributes Attributes, object? Constant)> Parameters(string source, string methodName)
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(source)));
        var reader = pe.GetMetadataReader();
        var method = reader.MethodDefinitions.Select(reader.GetMethodDefinition)
            .Single(method => reader.GetString(method.Name) == methodName);

        return
        [
            .. method.GetParameters().Select(reader.GetParameter).Select(parameter =>
            {
                if (parameter.GetDefaultValue() is { IsNil: false } handle)
                {
                    var constant = reader.GetConstant(handle);
                    return (parameter.Attributes, reader.GetBlobReader(constant.Value).ReadConstant(constant.TypeCode));
                }

                return (parameter.Attributes, (object?)null);
            }),
        ];
    }

    private static List<string> MethodNames(string source)
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(source)));
        return MethodNames(pe.GetMetadataReader());
    }

    private static List<string> MethodNames(MetadataReader reader)
        => [.. reader.MethodDefinitions.Select(handle => reader.GetString(reader.GetMethodDefinition(handle).Name))];
}
