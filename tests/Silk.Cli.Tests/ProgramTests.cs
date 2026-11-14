using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Cli.Tests;

public sealed class ProgramTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"silk_cli_{Guid.NewGuid():N}");
    private readonly string _sourcePath;
    private readonly string _outputPath;

    public ProgramTests()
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

    private static DiagnosticBag CompileWithCrashingEmitter(
        SourceText source, string moduleName, string outputPath, CompilationOptions options) =>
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
            (source, moduleName, outputPath, options) => new Compilation(source, moduleName, options).Compile(outputPath));

        Assert.Equal(0, exitCode);
        Assert.Empty(stderr.ToString());
        Assert.True(File.Exists(_outputPath));
    }

    [Fact]
    public void Run_TargetNet10_CompilesForNet10()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        CompilationOptions? received = null;

        var exitCode = Program.Run(
            [_sourcePath, "--target", "net10.0", "-o", _outputPath], stdout, stderr,
            (source, moduleName, outputPath, options) =>
            {
                received = options;
                return new Compilation(source, moduleName, options).Compile(outputPath);
            });

        Assert.Equal(0, exitCode);
        Assert.Empty(stderr.ToString());
        Assert.Same(TargetFramework.Net10, received?.TargetFramework);
        Assert.True(File.Exists(_outputPath));
    }

    [Fact]
    public void Run_NoTarget_CompilesForNet10()
    {
        CompilationOptions? received = null;

        var exitCode = Program.Run(
            [_sourcePath, "-o", _outputPath], new StringWriter(), new StringWriter(),
            (_, _, _, options) =>
            {
                received = options;
                return new DiagnosticBag();
            });

        Assert.Equal(0, exitCode);
        Assert.Same(TargetFramework.Net10, received?.TargetFramework);
    }

    [Fact]
    public void Run_UnsupportedTarget_ListsValidTargetsAndExitsNonZero()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var compiled = false;

        var exitCode = Program.Run(
            [_sourcePath, "--target", "net8.0", "-o", _outputPath], stdout, stderr,
            (_, _, _, _) =>
            {
                compiled = true;
                return new DiagnosticBag();
            });

        Assert.Equal(1, exitCode);
        Assert.Equal(
            $"Error: Unknown target 'net8.0'. Valid targets: net10.0{Environment.NewLine}",
            stderr.ToString());
        Assert.False(compiled);
        Assert.False(File.Exists(_outputPath));
    }

    [Fact]
    public void Run_TargetWithoutValue_ReportsMissingArgumentAndExitsNonZero()
    {
        var stderr = new StringWriter();
        var compiled = false;

        var exitCode = Program.Run(
            [_sourcePath, "--target"], new StringWriter(), stderr,
            (_, _, _, _) =>
            {
                compiled = true;
                return new DiagnosticBag();
            });

        Assert.Equal(1, exitCode);
        Assert.Equal(
            $"Error: --target requires an argument. Valid targets: net10.0{Environment.NewLine}",
            stderr.ToString());
        Assert.False(compiled);
    }

    [Fact]
    public void Run_Help_ListsTargetOptionWithValidTargetsAndDefault()
    {
        var stdout = new StringWriter();

        var exitCode = Program.Run(["--help"], stdout, new StringWriter(), (_, _, _, _) => new DiagnosticBag());

        Assert.Equal(0, exitCode);
        var lines = stdout.ToString().Split(Environment.NewLine);
        Assert.Equal("Usage: silk <source.silk> [-o <output.dll>] [--target <framework>]", lines[0]);
        Assert.Contains("  --target <framework>       Target framework: net10.0 (default: net10.0)", lines);
    }

    [Fact]
    public void Run_Help_PrintsCompleteUsageWithPlatformLineEndings()
    {
        var stdout = new StringWriter();

        Program.Run(["--help"], stdout, new StringWriter(), (_, _, _, _) => new DiagnosticBag());

        var expected = """
            Usage: silk <source.silk> [-o <output.dll>] [--target <framework>]

            Options:
              -o, --output <path>        Specify output assembly path
              --target <framework>       Target framework: net10.0 (default: net10.0)
              -h, --help                 Show this help message

            """.ReplaceLineEndings();
        Assert.Equal(expected, stdout.ToString());
    }
}
