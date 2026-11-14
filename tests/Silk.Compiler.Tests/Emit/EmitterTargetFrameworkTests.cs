using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Emit;

public sealed class EmitterTargetFrameworkTests : IDisposable
{
    private const string Source = """
        func Main() {
            Print("Hello")
        }
        """;

    private readonly string _outputPath = Path.Combine(Path.GetTempPath(), $"target_{Guid.NewGuid():N}.dll");

    public void Dispose()
    {
        File.Delete(_outputPath);
        File.Delete(Path.ChangeExtension(_outputPath, ".runtimeconfig.json"));
    }

    private void Compile(CompilationOptions options)
    {
        var diagnostics = new Compilation(SourceText.From(Source), "program", options).Compile(_outputPath);
        Assert.False(diagnostics.HasErrors, string.Join(", ", diagnostics));
    }

    [Fact]
    public void Emit_Net10_ReferencesFrameworkAssembliesAtVersion10()
    {
        Compile(new CompilationOptions(TargetFramework.Net10));

        using var pe = new PEReader(File.OpenRead(_outputPath));
        var reader = pe.GetMetadataReader();
        var references = reader.AssemblyReferences
            .Select(reader.GetAssemblyReference)
            .Select(r => (Name: reader.GetString(r.Name), r.Version))
            .OrderBy(r => r.Name, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            [("System.Console", new Version(10, 0, 0, 0)), ("System.Runtime", new Version(10, 0, 0, 0))],
            references);
    }

    [Fact]
    public void Emit_Net10_WritesNet10RuntimeConfig()
    {
        Compile(new CompilationOptions(TargetFramework.Net10));

        using var config = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(_outputPath, ".runtimeconfig.json")));
        var runtimeOptions = config.RootElement.GetProperty("runtimeOptions");
        var framework = runtimeOptions.GetProperty("framework");
        Assert.Equal("net10.0", runtimeOptions.GetProperty("tfm").GetString());
        Assert.Equal("Microsoft.NETCore.App", framework.GetProperty("name").GetString());
        Assert.Equal("10.0.0", framework.GetProperty("version").GetString());
    }

    [Fact]
    public void CompilationOptions_Default_TargetsNet10()
    {
        Assert.Same(TargetFramework.Net10, CompilationOptions.Default.TargetFramework);
    }

    [Fact]
    public void TargetFramework_All_IsNet10Only()
    {
        Assert.Equal([TargetFramework.Net10], TargetFramework.All);
    }

    [Theory]
    [InlineData("net10.0", true)]
    [InlineData("net8.0", false)]
    [InlineData("NET10.0", false)]
    [InlineData("", false)]
    public void TargetFramework_TryParse_AcceptsOnlyKnownMonikers(string moniker, bool expected)
    {
        var parsed = TargetFramework.TryParse(moniker, out var target);

        Assert.Equal(expected, parsed);
        Assert.Equal(expected ? TargetFramework.Net10 : null, target);
    }
}
