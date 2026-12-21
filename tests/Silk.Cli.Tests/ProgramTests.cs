using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Cli.Tests;

public sealed class ProgramTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly string _sourcePath;
    private readonly string _outputPath;

    public ProgramTests()
    {
        _sourcePath = _directory.Combine("program.silk");
        _outputPath = _directory.Combine("program.dll");
        File.WriteAllText(_sourcePath, """
            func Main() {
                Print("Hello")
            }
            """);
    }

    public void Dispose() => _directory.Dispose();

    private static DiagnosticBag CompileWithCrashingEmitter(
        SourceText source, string moduleName, string outputPath, CompilationOptions options) =>
        new Compilation(source, options, (_, _) => throw new InvalidOperationException("Unknown binary operator 'Foo'."))
            .Compile(new DiskAssemblyOutput(outputPath));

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
    public void Run_ReturnTypeCycle_PrintsEachErrorFollowedByItsNoteOnLinesOfTheirOwn()
    {
        File.WriteAllText(_sourcePath, """
            func F() = G()
            func G() = F()
            func Main() { }
            """);
        // The writer's own line ending ends each note's line too.
        var stderr = new StringWriter { NewLine = "\r\n" };

        var exitCode = Program.Run([_sourcePath, "-o", _outputPath], new StringWriter(), stderr,
            (source, moduleName, outputPath, options) => new Compilation(source, moduleName, options).Compile(new DiskAssemblyOutput(outputPath)));

        Assert.Equal(1, exitCode);
        Assert.Equal(
            string.Join("\r\n",
                $"{_sourcePath}:1:6: error: The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation",
                $"{_sourcePath}:1:12: note: 'F' calls 'G' here",
                $"{_sourcePath}:2:6: error: The return type of 'G' cannot be inferred because its body depends on it; add a return type annotation",
                $"{_sourcePath}:2:12: note: 'G' calls 'F' here",
                ""),
            stderr.ToString());
        Assert.False(File.Exists(_outputPath));
    }

    [Fact]
    public async Task Main_SuccessfulCompilation_ExitsZeroAndWritesAnAssemblyThatRuns()
    {
        var exitCode = Program.Main([_sourcePath, "-o", _outputPath]);

        Assert.Equal(0, exitCode);
        var result = await ProcessRunner.RunAssemblyAsync(_outputPath);
        Assert.Empty(result.Error);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("Hello\n", result.Output);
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
                return new Compilation(source, moduleName, options).Compile(new DiskAssemblyOutput(outputPath));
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

    [Theory]
    [InlineData("net8.0")]
    [InlineData("netstandard2.1")]
    public void Run_UnsupportedTarget_ListsValidTargetsAndExitsNonZero(string target)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var compiled = false;

        var exitCode = Program.Run(
            [_sourcePath, "--target", target, "-o", _outputPath], stdout, stderr,
            (_, _, _, _) =>
            {
                compiled = true;
                return new DiagnosticBag();
            });

        Assert.Equal(1, exitCode);
        Assert.Equal(
            $"Error: Unknown target '{target}'. Valid targets: net10.0{Environment.NewLine}",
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
    public void Run_Help_PrintsCompleteUsageWithTheWritersLineEndings()
    {
        const string newLine = "\r\n";
        var stdout = new StringWriter { NewLine = newLine };

        var exitCode = Program.Run(["--help"], stdout, new StringWriter(), (_, _, _, _) => new DiagnosticBag());

        Assert.Equal(0, exitCode);
        Assert.Equal(Usage.ReplaceLineEndings(newLine), stdout.ToString());
    }

    [Theory]
    [InlineData("-o")]
    [InlineData("--output")]
    public void Run_OutputWithoutValue_ReportsMissingArgumentAndExitsNonZero(string option)
    {
        var stderr = new StringWriter();

        var exitCode = Program.Run([_sourcePath, option], new StringWriter(), stderr, CompileMustNotRun);

        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: -o/--output requires an argument{Environment.NewLine}", stderr.ToString());
    }

    [Fact]
    public void Run_UnknownOption_ReportsOptionAndExitsNonZero()
    {
        var stderr = new StringWriter();

        var exitCode = Program.Run([_sourcePath, "--verbose"], new StringWriter(), stderr, CompileMustNotRun);

        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: Unknown option '--verbose'{Environment.NewLine}", stderr.ToString());
    }

    [Fact]
    public void Run_MultipleSourceFiles_ReportsUnsupportedAndExitsNonZero()
    {
        var stderr = new StringWriter();

        var exitCode = Program.Run([_sourcePath, _sourcePath], new StringWriter(), stderr, CompileMustNotRun);

        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: Multiple source files not supported{Environment.NewLine}", stderr.ToString());
    }

    [Fact]
    public void Run_NoSourceFile_ReportsMissingSourcePrintsUsageAndExitsNonZero()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = Program.Run(["-o", _outputPath], stdout, stderr, CompileMustNotRun);

        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: No source file specified{Environment.NewLine}", stderr.ToString());
        Assert.Equal(Usage.ReplaceLineEndings(), stdout.ToString());
    }

    [Fact]
    public void Run_SourceFileNotFound_ReportsPathAndExitsNonZero()
    {
        var missingPath = _directory.Combine("missing.silk");
        var stderr = new StringWriter();

        var exitCode = Program.Run([missingPath], new StringWriter(), stderr, CompileMustNotRun);

        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: Source file not found: {missingPath}{Environment.NewLine}", stderr.ToString());
    }

    private const string Usage = """
        Usage: silk <source.silk> [-o <output.dll>] [--target <framework>]

        Options:
          -o, --output <path>        Specify output assembly path
          --target <framework>       Target framework: net10.0 (default: net10.0)
          -h, --help                 Show this help message

        """;

    private static DiagnosticBag CompileMustNotRun(
        SourceText source, string moduleName, string outputPath, CompilationOptions options) =>
        throw new InvalidOperationException("The compiler must not run.");
}
