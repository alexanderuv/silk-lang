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
    public void Emitter_WithEmptyProgram_ProducesNoDiagnostics()
    {
        var program = new LoweredProgram(functions: [], mainFunction: null);

        var emitter = new Emitter(program, "test", TargetFramework.Net10);
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var diagnostics = emitter.Emit(outputPath);

            // For now, emitter stub should produce no diagnostics
            Assert.False(diagnostics.HasErrors);
        }
        finally
        {
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }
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
    public void Emitter_RejectsAStringConcatenation()
    {
        AssertEmittingUnloweredThrows("func Main() { let s = \"a\" + 1 }", "A string concatenation is not expected after lowering.");
    }

    [Fact]
    public void Emitter_RejectsAPrintOfAValueThatIsNotAString()
    {
        AssertEmittingUnloweredThrows("func Main() { Print(1) }", "Print of a value that is not a String is not expected after lowering.");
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

    /// <summary>
    /// Asserts that emitting <paramref name="source"/>, bound but not lowered, throws
    /// with <paramref name="message"/>.
    /// </summary>
    private static void AssertEmittingUnloweredThrows(string source, string message)
    {
        var bound = BinderTestHelper.AssertNoDiagnostics(source);
        var program = new LoweredProgram(bound.Functions, bound.MainFunction);
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var exception = Assert.Throws<UnreachableException>(
                () => new Emitter(program, "test", TargetFramework.Net10).Emit(outputPath));
            Assert.Equal(message, exception.Message);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }
}
