using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

public sealed class EmitterTargetFrameworkTests
{
    private const string Source = """
        func Main() {
            Print("Hello")
        }
        """;

    private static PEReader Compile(CompilationOptions options)
    {
        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(SourceText.From(Source), "program", options).Compile(output);
        Assert.False(diagnostics.HasErrors, string.Join(", ", diagnostics));
        Assert.Same(options.TargetFramework, output.Target);
        IlVerifier.AssertVerifies([.. output.Image]);
        return new PEReader(output.Image);
    }

    [Fact]
    public void Emit_Net10_ReferencesFrameworkAssembliesAtVersion10()
    {
        using var pe = Compile(new CompilationOptions(TargetFramework.Net10));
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
