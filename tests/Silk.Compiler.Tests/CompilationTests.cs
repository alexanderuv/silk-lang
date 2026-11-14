using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests;

public sealed class CompilationTests : IDisposable
{
    private const string Source = """
        func Main() {
            Print("Hello")
        }
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}");
    private readonly string _outputPath;

    public CompilationTests()
    {
        Directory.CreateDirectory(_directory);
        _outputPath = Path.Combine(_directory, "program.dll");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static Compilation CompilationThatThrows(Exception exception, Action<string>? beforeThrow = null) =>
        new(SourceText.From(Source), (BoundProgram _, string outputPath) =>
        {
            beforeThrow?.Invoke(outputPath);
            throw exception;
        });

    [Fact]
    public void Compile_ExceptionDuringCompilation_ReturnsInternalCompilerError()
    {
        var compilation = CompilationThatThrows(new InvalidOperationException("Unknown binary operator 'Foo'."));

        var diagnostics = compilation.Compile(_outputPath);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Internal.InternalCompilerError, diagnostic.Descriptor);
        Assert.Equal("SILK9001", diagnostic.Descriptor.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Internal compiler error: Unknown binary operator 'Foo'.", diagnostic.Message);
    }

    [Fact]
    public void Compile_ExceptionAfterOutputWritten_LeavesNoAssemblyOnDisk()
    {
        var compilation = CompilationThatThrows(new InvalidOperationException("boom"), outputPath =>
        {
            File.WriteAllText(outputPath, "partial");
            File.WriteAllText(Path.ChangeExtension(outputPath, ".runtimeconfig.json"), "{}");
        });

        compilation.Compile(_outputPath);

        Assert.False(File.Exists(_outputPath));
        Assert.False(File.Exists(Path.ChangeExtension(_outputPath, ".runtimeconfig.json")));
    }

    [Fact]
    public void Compile_ExceptionWithAssemblyFromEarlierBuild_LeavesNoAssemblyOnDisk()
    {
        File.WriteAllText(_outputPath, "earlier build");

        CompilationThatThrows(new InvalidOperationException("boom")).Compile(_outputPath);

        Assert.False(File.Exists(_outputPath));
    }

    [Fact]
    public void Compile_OutputCannotBeDeleted_StillReturnsInternalCompilerError()
    {
        if (OperatingSystem.IsWindows())
            return; // Read-only directories do not block deletion on Windows.

        File.WriteAllText(_outputPath, "earlier build");
        File.SetUnixFileMode(_directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var diagnostics = CompilationThatThrows(new InvalidOperationException("boom")).Compile(_outputPath);

            var diagnostic = Assert.Single(diagnostics);
            Assert.Same(DiagnosticDescriptors.Internal.InternalCompilerError, diagnostic.Descriptor);
        }
        finally
        {
            File.SetUnixFileMode(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Compile_Cancellation_IsNotSwallowed()
    {
        var compilation = CompilationThatThrows(new OperationCanceledException());

        Assert.Throws<OperationCanceledException>(() => compilation.Compile(_outputPath));
    }

    [Fact]
    public void Compile_WithoutException_WritesAssembly()
    {
        var diagnostics = new Compilation(SourceText.From(Source), "program").Compile(_outputPath);

        Assert.False(diagnostics.HasErrors, string.Join(", ", diagnostics));
        Assert.True(File.Exists(_outputPath));
    }
}
