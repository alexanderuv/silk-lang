using Silk.Cli;
using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"silk_cli_{Guid.NewGuid():N}");
    private readonly string _sourcePath;
    private readonly string _outputPath;

    public CliTests()
    {
        Directory.CreateDirectory(_directory);
        _sourcePath = Path.Combine(_directory, "program.silk");
        _outputPath = Path.Combine(_directory, "program.dll");
        File.WriteAllText(_sourcePath, """
            func Main() {
                Print("Hello")
            }
            """);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static DiagnosticBag CompileWithCrashingEmitter(SourceText source, string moduleName, string outputPath) =>
        new Compilation(source, (_, _) => throw new InvalidOperationException("Unknown binary operator 'Foo'."))
            .Compile(outputPath);

    [Fact]
    public void Run_InternalCompilerError_PrintsDiagnosticWithoutStackTraceAndExitsNonZero()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = Program.Run([_sourcePath, "-o", _outputPath], stdout, stderr, CompileWithCrashingEmitter);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            $"{_sourcePath}:1:1: error: Internal compiler error: Unknown binary operator 'Foo'.{Environment.NewLine}",
            stderr.ToString());
        Assert.Empty(stdout.ToString());
        Assert.False(File.Exists(_outputPath));
    }

    [Fact]
    public void Run_SuccessfulCompilation_WritesAssemblyAndExitsZero()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = Program.Run(
            [_sourcePath, "-o", _outputPath], stdout, stderr,
            (source, moduleName, outputPath) => new Compilation(source, moduleName).Compile(outputPath));

        Assert.Equal(0, exitCode);
        Assert.Empty(stderr.ToString());
        Assert.True(File.Exists(_outputPath));
    }
}
