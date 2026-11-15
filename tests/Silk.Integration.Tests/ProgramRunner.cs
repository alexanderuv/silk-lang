using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.Loader;
using Silk.Compiler;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Emit;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

/// <summary>
/// Compiles inline Silk source through the full pipeline and executes the result.
/// </summary>
internal static class ProgramRunner
{
    /// <summary>
    /// The result of running a compiled program.
    /// </summary>
    public sealed record RunResult(int ExitCode, string Output, string Error);

    /// <summary>
    /// Compiles <paramref name="source"/> as module <paramref name="moduleName"/>,
    /// asserting there are no errors and that the emitted assembly passes ILVerify,
    /// and returns the bytes of the emitted assembly.
    /// </summary>
    public static byte[] CompileToBytes(string source, string moduleName = "program")
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll");
        try
        {
            CompileTo(source, moduleName, outputPath);
            var assembly = File.ReadAllBytes(outputPath);
            IlVerifier.AssertVerifies(assembly);
            return assembly;
        }
        finally
        {
            DeleteOutputs(outputPath);
        }
    }

    /// <summary>
    /// Compiles <paramref name="source"/> as <see cref="CompileToBytes"/> does, loads the
    /// assembly into a collectible load context, and passes its <c>Program</c> type to
    /// <paramref name="inspect"/>, the way another .NET language sees it. The context is
    /// unloaded afterwards.
    /// </summary>
    public static void WithLoadedProgram(string source, Action<Type> inspect)
    {
        var context = new AssemblyLoadContext("silk-program", isCollectible: true);
        try
        {
            var assembly = context.LoadFromStream(new MemoryStream(CompileToBytes(source)));
            inspect(assembly.GetType("Program", throwOnError: true)!);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting there are no errors and that the
    /// emitted assembly passes ILVerify, runs it with <c>dotnet</c>, and returns its exit
    /// code and output (with <c>\n</c> line endings).
    /// <paramref name="inspectAssembly"/>, if given, receives the bytes of the assembly
    /// that is run, before it runs.
    /// </summary>
    public static async Task<RunResult> RunAsync(
        string source,
        IReadOnlyDictionary<string, string>? environment = null,
        Action<byte[]>? inspectAssembly = null)
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll");
        try
        {
            CompileTo(source, "program", outputPath);
            inspectAssembly?.Invoke(File.ReadAllBytes(outputPath));

            return await RunAssemblyAsync(outputPath, environment);
        }
        finally
        {
            DeleteOutputs(outputPath);
        }
    }

    /// <summary>
    /// Asserts that the compiled assembly at <paramref name="assemblyPath"/> passes ILVerify,
    /// runs it with <c>dotnet</c> and returns its exit code and output (with <c>\n</c> line endings).
    /// </summary>
    public static async Task<RunResult> RunAssemblyAsync(string assemblyPath, IReadOnlyDictionary<string, string>? environment = null)
    {
        IlVerifier.AssertVerifies(assemblyPath);

        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"\"{assemblyPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var (name, value) in environment ?? ReadOnlyDictionary<string, string>.Empty)
            startInfo.Environment[name] = value;

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start dotnet.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            Assert.Fail("Program did not exit within 30 seconds");
        }

        return new RunResult(process.ExitCode, (await output).Replace("\r\n", "\n", StringComparison.Ordinal), await error);
    }

    /// <summary>
    /// Asserts that <paramref name="source"/> compiles, exits with code 0 without
    /// writing to stderr, and prints exactly <paramref name="expectedOutput"/>.
    /// </summary>
    public static async Task AssertRunsAsync(string source, string expectedOutput)
    {
        var result = await RunAsync(source);
        Assert.Empty(result.Error);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(expectedOutput, result.Output);
    }

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting it fails without producing an
    /// assembly, and returns the diagnostics together with the source text for
    /// line/column checks.
    /// </summary>
    public static (DiagnosticBag Diagnostics, SourceText Source) CompileWithErrors(string source)
    {
        var text = SourceText.From(source);
        var outputPath = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll");
        try
        {
            var diagnostics = new Compilation(text, "program").Compile(outputPath);
            Assert.True(diagnostics.HasErrors, "Expected compilation to fail");
            Assert.False(File.Exists(outputPath), "No assembly should be emitted when there are errors");
            return (diagnostics, text);
        }
        finally
        {
            DeleteOutputs(outputPath);
        }
    }

    /// <summary>
    /// Compiles <paramref name="source"/> as <see cref="Compilation"/> does by default,
    /// asserting there are no errors and that the program reaching the emitter holds
    /// only the basic nodes lowering leaves.
    /// </summary>
    private static void CompileTo(string source, string moduleName, string outputPath)
    {
        var diagnostics = new Compilation(SourceText.From(source), (program, path) =>
        {
            LoweredTree.AssertLowered(program);
            return new Emitter(program, moduleName, CompilationOptions.Default.TargetFramework).Emit(path);
        }).Compile(outputPath);
        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
    }

    /// <summary>
    /// Runs every phase of <see cref="Compilation"/> before emission on <paramref name="source"/>,
    /// asserting there are no errors, and returns the lowered program that would be emitted.
    /// </summary>
    public static LoweredProgram Lower(string source)
    {
        LoweredProgram? lowered = null;
        var diagnostics = new Compilation(SourceText.From(source), (program, _) =>
        {
            lowered = program;
            return new DiagnosticBag();
        }).Compile(Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll"));

        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
        Assert.NotNull(lowered);
        return lowered;
    }

    /// <summary>
    /// Deletes the assembly at <paramref name="outputPath"/> and its runtime configuration.
    /// </summary>
    public static void DeleteOutputs(string outputPath)
    {
        File.Delete(outputPath);
        File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
    }
}
