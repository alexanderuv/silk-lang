using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Emit;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Binding;
using Silk.Compiler.Tests.Lowering;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

public sealed class EmitterTests
{
    [Fact]
    public void Emit_ProgramWithoutMain_EmitsAnAssemblyWithoutEntryPoint()
    {
        var program = new LoweredProgram(types: [], BoundTopLevelProperties.None, functions: [], mainFunction: null, @namespace: "");

        var image = new Emitter(program, "test", TestReferences.LoadCore(CompilationOptions.Default)).Emit();

        IlVerifier.AssertVerifies([.. image]);
        using var pe = new PEReader(image);
        Assert.Equal(0, pe.PEHeaders.CorHeader!.EntryPointTokenOrRelativeVirtualAddress);
        var reader = pe.GetMetadataReader();
        Assert.Equal("test", reader.GetString(reader.GetAssemblyDefinition().Name));
    }

    [Fact]
    public void FirstTypeDefinition_IsTheModuleType_SoProgramIsVisibleToOtherLanguages()
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes("func Main() { }")));
        var reader = pe.GetMetadataReader();

        Assert.Equal(
            [("", "<Module>"), ("", "Program")],
            reader.TypeDefinitions.Select(reader.GetTypeDefinition)
                .Select(type => (reader.GetString(type.Namespace), reader.GetString(type.Name))));
        var module = reader.GetTypeDefinition(reader.TypeDefinitions.First());
        Assert.Empty(module.GetMethods());
        Assert.True(module.BaseType.IsNil);
    }

    [Fact]
    public void Program_IsInTheNamespaceOfTheFile()
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes("namespace Com.Example\nfunc Main() { }")));
        var reader = pe.GetMetadataReader();

        var program = reader.GetTypeDefinition(reader.TypeDefinitions.Last());
        Assert.Equal(("Com.Example", "Program"), (reader.GetString(program.Namespace), reader.GetString(program.Name)));
    }

    // Runtime semantics 11.4: the mark tells a Silk assembly from any other .NET one.
    [Theory]
    [InlineData("func Main() { }")]
    [InlineData("namespace A\nstruct S(let N: Int)\nfunc Main() { }")]
    public void Assembly_IsMarkedAsOneOfSilk(string source)
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(source)));
        var reader = pe.GetMetadataReader();

        var value = GetValueOfAssemblyAttribute(reader, "System.Reflection", "AssemblyMetadataAttribute");
        Assert.Equal(1, value.ReadUInt16()); // The prolog
        Assert.Equal(("Silk.MetadataVersion", "1"), (value.ReadSerializedString(), value.ReadSerializedString()));
        Assert.Equal(0, value.ReadUInt16()); // No named arguments
        Assert.Equal(0, value.RemainingBytes);
    }

    // Runtime semantics 10.8: a 'catch' also gets a thrown object that is no exception.
    [Fact]
    public void Assembly_WrapsThrownObjectsThatAreNoExceptions()
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes("func Main() { }")));
        var reader = pe.GetMetadataReader();

        var value = GetValueOfAssemblyAttribute(reader, "System.Runtime.CompilerServices", "RuntimeCompatibilityAttribute");
        Assert.Equal(1, value.ReadUInt16()); // The prolog
        Assert.Equal(1, value.ReadUInt16()); // One named argument
        Assert.Equal((CustomAttributeNamedArgumentKind.Property, SerializationTypeCode.Boolean), ((CustomAttributeNamedArgumentKind)value.ReadByte(), value.ReadSerializationTypeCode()));
        Assert.Equal(("WrapNonExceptionThrows", true), (value.ReadSerializedString(), value.ReadBoolean()));
        Assert.Equal(0, value.RemainingBytes);
    }

    [Fact]
    public void Emitter_RejectsAStringConcatenation()
    {
        AssertEmittingUnloweredThrows("func Main() { let s = \"a\" + 1 }", "A string concatenation is not expected after lowering.");
    }

    [Fact]
    public void Emitter_RejectsACallOfAnIntrinsic()
    {
        AssertEmittingUnloweredThrows("func Main() { Print(1) }", "A call of the intrinsic 'Print' is not expected after lowering.");
        AssertEmittingUnloweredThrows("func Main() { 1.ToLong() }", "A call of the intrinsic 'ToLong' is not expected after lowering.");
    }

    [Fact]
    public void Emitter_RejectsACallWithArgumentsOutOfParameterOrder()
    {
        AssertEmittingUnloweredThrows("""
            func Pair(first: Int, second: Int): Int = first - second
            func Main() {
                Pair(second: 1, first: 2)
            }
            """, "A call to 'Pair' with arguments out of parameter order is not expected after lowering.");
    }

    [Theory]
    [InlineData("Any", new[] { "ldarg.0", "ldnull", "cgt.un", "ret" })]
    [InlineData("Bool", new[] { "ldarg.0", "isinst Boolean", "ldnull", "cgt.un", "ret" })]
    public void TypeTestThatIsNoCondition_PushesABool(string testedType, string[] expected)
    {
        var bound = BinderTestHelper.AssertNoDiagnostics("func F(x: Any): Bool = true\nfunc Main() { }");
        var parameter = bound.Functions.Single(static function => function.Symbol.Name == "F").Parameters[0];
        var program = NodeReplacer.Lower(bound, forLiteral: literal => new BoundTypeTestExpression(
            literal.Syntax, new BoundParameterExpression(literal.Syntax, parameter), testedType == "Any" ? TypeSymbol.Any : TypeSymbol.Bool));

        byte[] image = [.. new Emitter(program, "test", TestReferences.LoadCore(CompilationOptions.Default)).Emit()];

        IlVerifier.AssertVerifies(image);
        Assert.Equal(expected, ILReader.Instructions(image, "F"));
    }

    /// <summary>
    /// Asserts that emitting <paramref name="source"/>, bound but not lowered, throws
    /// with <paramref name="message"/>.
    /// </summary>
    private static void AssertEmittingUnloweredThrows(string source, string message)
    {
        var bound = BinderTestHelper.AssertNoDiagnostics(source);
        var program = new LoweredProgram(bound.Types, bound.Properties, bound.Functions, bound.MainFunction, bound.Namespace);
        var exception = Assert.Throws<UnreachableException>(
            () => new Emitter(program, "test", TestReferences.LoadCore(CompilationOptions.Default)).Emit());
        Assert.Equal(message, exception.Message);
    }

    /// <summary>
    /// Gets the value of the only attribute of the assembly whose type is <paramref name="name"/> in <paramref name="namespace"/>.
    /// </summary>
    private static BlobReader GetValueOfAssemblyAttribute(MetadataReader reader, string @namespace, string name)
        => reader.GetBlobReader(Assert.Single(
            reader.GetAssemblyDefinition().GetCustomAttributes().Select(reader.GetCustomAttribute),
            attribute =>
            {
                var type = reader.GetTypeReference((TypeReferenceHandle)reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent);
                return (reader.GetString(type.Namespace), reader.GetString(type.Name)) == (@namespace, name);
            }).Value);
}
