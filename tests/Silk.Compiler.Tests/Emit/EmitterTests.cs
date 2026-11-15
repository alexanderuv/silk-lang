using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Emit;
using Silk.Compiler.Lowering;
using Silk.Compiler.Tests.Binding;

namespace Silk.Compiler.Tests.Emit;

public sealed class EmitterTests
{
    [Fact]
    public void Emit_ProgramWithoutMain_EmitsAnAssemblyWithoutEntryPoint()
    {
        var program = new LoweredProgram(functions: [], mainFunction: null);

        var image = new Emitter(program, "test", TargetFramework.Net10).Emit();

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
    public void Emitter_RejectsACallWithArgumentsOutOfParameterOrder()
    {
        var bound = BinderTestHelper.AssertNoDiagnostics("""
            func Pair(first: Int, second: Int): Int = first - second
            func Main() {
                Pair(second: 1, first: 2)
            }
            """);
        var program = new LoweredProgram(bound.Functions, bound.MainFunction);
        var exception = Assert.Throws<UnreachableException>(
            () => new Emitter(program, "test", TargetFramework.Net10).Emit());
        Assert.Equal("A call to 'Pair' with arguments out of parameter order is not expected after lowering.", exception.Message);
    }
}
