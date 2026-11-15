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
        AssertEmittingUnloweredThrows("let s = \"a\" + 1", "A string concatenation is not expected after lowering.");
    }

    [Fact]
    public void Emitter_RejectsAPrintOfAValueThatIsNotAString()
    {
        AssertEmittingUnloweredThrows("Print(1)", "Print of a value that is not a String is not expected after lowering.");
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
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var exception = Assert.Throws<UnreachableException>(
                () => new Emitter(program, "test", TargetFramework.Net10).Emit(outputPath));
            Assert.Equal("A call to 'Pair' with arguments out of parameter order is not expected after lowering.", exception.Message);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }

    /// <summary>
    /// Asserts that emitting Main with <paramref name="body"/>, bound but not lowered,
    /// throws with <paramref name="message"/>.
    /// </summary>
    private static void AssertEmittingUnloweredThrows(string body, string message)
    {
        var bound = BinderTestHelper.AssertNoDiagnostics($$"""
            func Main() {
                {{body}}
            }
            """);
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
