using System.Collections.Immutable;
using System.Text.Json;

namespace Silk.Compiler.Tests;

public sealed class DiskAssemblyOutputTests : IDisposable
{
    private static readonly ImmutableArray<byte> Image = [0x4D, 0x5A, 1, 2, 3];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}");
    private readonly DiskAssemblyOutput _output;

    public DiskAssemblyOutputTests()
    {
        Directory.CreateDirectory(_directory);
        _output = new DiskAssemblyOutput(Path.Combine(_directory, "program.dll"));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Constructor_NullPath_Throws()
    {
        Assert.Throws<ArgumentNullException>("assemblyPath", () => new DiskAssemblyOutput(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_EmptyOrWhiteSpacePath_Throws(string assemblyPath)
    {
        Assert.Throws<ArgumentException>("assemblyPath", () => new DiskAssemblyOutput(assemblyPath));
    }

    [Fact]
    public void Write_DefaultImage_ThrowsAndWritesNothing()
    {
        Assert.Throws<ArgumentException>("image", () => _output.Write(default, TargetFramework.Net10));

        Assert.False(File.Exists(_output.AssemblyPath));
        Assert.False(File.Exists(_output.RuntimeConfigPath));
    }

    [Fact]
    public void Write_NullTarget_ThrowsAndWritesNothing()
    {
        Assert.Throws<ArgumentNullException>("target", () => _output.Write(Image, null!));

        Assert.False(File.Exists(_output.AssemblyPath));
        Assert.False(File.Exists(_output.RuntimeConfigPath));
    }

    [Fact]
    public void RuntimeConfigPath_IsBesideTheAssembly()
    {
        Assert.Equal(Path.Combine(_directory, "program.runtimeconfig.json"), _output.RuntimeConfigPath);
    }

    [Fact]
    public void Write_WritesTheImageToTheAssemblyPath()
    {
        _output.Write(Image, TargetFramework.Net10);

        Assert.Equal(Image.ToArray(), File.ReadAllBytes(_output.AssemblyPath));
    }

    [Fact]
    public void Write_Net10_WritesNet10RuntimeConfig()
    {
        _output.Write(Image, TargetFramework.Net10);

        using var config = JsonDocument.Parse(File.ReadAllText(_output.RuntimeConfigPath));
        var runtimeOptions = config.RootElement.GetProperty("runtimeOptions");
        var framework = runtimeOptions.GetProperty("framework");
        Assert.Equal("net10.0", runtimeOptions.GetProperty("tfm").GetString());
        Assert.Equal("Microsoft.NETCore.App", framework.GetProperty("name").GetString());
        Assert.Equal("10.0.0", framework.GetProperty("version").GetString());
    }

    [Fact]
    public void Write_ReplacesAnEarlierBuild()
    {
        File.WriteAllText(_output.AssemblyPath, "earlier build");
        File.WriteAllText(_output.RuntimeConfigPath, "{}");

        _output.Write(Image, TargetFramework.Net10);

        Assert.Equal(Image.ToArray(), File.ReadAllBytes(_output.AssemblyPath));
        Assert.Contains("net10.0", File.ReadAllText(_output.RuntimeConfigPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_RuntimeConfigCannotBeWritten_LeavesNoAssembly()
    {
        // A directory where the runtime configuration belongs makes its write fail after the
        // assembly has been written.
        Directory.CreateDirectory(_output.RuntimeConfigPath);

        var exception = Record.Exception(() => _output.Write(Image, TargetFramework.Net10));

        Assert.True(exception is IOException or UnauthorizedAccessException, $"Unexpected exception: {exception}");
        Assert.False(File.Exists(_output.AssemblyPath));
    }

    [Fact]
    public void Write_AssemblyCannotBeWritten_LeavesNoRuntimeConfigFromAnEarlierBuild()
    {
        // A directory where the assembly belongs makes its write fail, beside the runtime
        // configuration of an earlier build.
        Directory.CreateDirectory(_output.AssemblyPath);
        File.WriteAllText(_output.RuntimeConfigPath, "{}");

        var exception = Record.Exception(() => _output.Write(Image, TargetFramework.Net10));

        Assert.True(exception is IOException or UnauthorizedAccessException, $"Unexpected exception: {exception}");
        Assert.False(File.Exists(_output.RuntimeConfigPath));
    }
}
