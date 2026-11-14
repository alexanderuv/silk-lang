using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

/// <summary>
/// Compiling the same source with the same module name produces the same assembly.
/// </summary>
public class DeterminismTests
{
    private const string Greeting = """
        func Main() {
            Print("Hello, World!")
        }
        """;

    private const string Countdown = """
        func Main() {
            var i = 3
            while i > 0 {
                Print(i)
                i = i - 1
            }
        }
        """;

    private static byte[] CompileToBytes(string source, string moduleName = "program")
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll");
        try
        {
            var diagnostics = new Compilation(SourceText.From(source), moduleName).Compile(outputPath);
            Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
            return File.ReadAllBytes(outputPath);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }

    private static Guid ReadMvid(byte[] assembly)
    {
        using var pe = new PEReader(new MemoryStream(assembly));
        var reader = pe.GetMetadataReader();
        return reader.GetGuid(reader.GetModuleDefinition().Mvid);
    }

    [Fact]
    public void SameSource_ProducesByteIdenticalAssemblies()
    {
        var first = CompileToBytes(Countdown);
        var second = CompileToBytes(Countdown);

        Assert.Equal(first, second);
    }

    [Fact]
    public void DifferentSources_HaveDifferentMvids()
    {
        var greeting = ReadMvid(CompileToBytes(Greeting));
        var countdown = ReadMvid(CompileToBytes(Countdown));

        Assert.NotEqual(greeting, countdown);
    }

    [Fact]
    public void DifferentModuleNames_HaveDifferentMvids()
    {
        var first = ReadMvid(CompileToBytes(Greeting, "first"));
        var second = ReadMvid(CompileToBytes(Greeting, "second"));

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Mvid_IsNotEmpty()
    {
        Assert.NotEqual(Guid.Empty, ReadMvid(CompileToBytes(Greeting)));
    }

    [Fact]
    public void PeTimestamp_IsDerivedFromContent()
    {
        using var first = new PEReader(new MemoryStream(CompileToBytes(Greeting)));
        using var second = new PEReader(new MemoryStream(CompileToBytes(Countdown)));

        // A content-derived stamp differs between programs and has the high bit set,
        // which marks it as not a real time.
        Assert.NotEqual(first.PEHeaders.CoffHeader.TimeDateStamp, second.PEHeaders.CoffHeader.TimeDateStamp);
        Assert.True(first.PEHeaders.CoffHeader.TimeDateStamp < 0);
    }

    [Fact]
    public void DeterministicAssembly_Runs()
    {
        ProgramRunner.AssertRuns(Countdown, "3\n2\n1\n");
    }
}
