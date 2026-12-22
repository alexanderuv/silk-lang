using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Silk.Compiler;

namespace Silk.Testing;

/// <summary>
/// Runs compiled programs as <c>dotnet</c> processes, the way a user runs them.
/// </summary>
/// <remarks>
/// Most tests run programs in this process with <see cref="ProgramRunner"/>. A process run is
/// for what only a real process shows: its exit code, what an unhandled exception does to it,
/// and that the assembly starts with the <c>.runtimeconfig.json</c> written beside it.
/// </remarks>
internal static class ProcessRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How a program run as a process ended.
    /// </summary>
    /// <param name="ExitCode">The process exit code.</param>
    /// <param name="Output">What the process wrote to stdout, with <c>\n</c> line endings.</param>
    /// <param name="Error">What the process wrote to stderr.</param>
    public sealed record Result(int ExitCode, string Output, string Error);

    /// <summary>
    /// Compiles <paramref name="source"/> as <see cref="ProgramRunner.CompileToBytes"/> does,
    /// writes the assembly and its runtime configuration to a temporary directory as the command
    /// line does, and runs it with <c>dotnet</c>. The directory is deleted afterwards.
    /// </summary>
    public static async Task<Result> RunAsync(string source, IReadOnlyDictionary<string, string>? environment = null)
    {
        var assembly = ProgramRunner.CompileToBytes(source);

        using var directory = new TemporaryDirectory();
        var output = new DiskAssemblyOutput(directory.Combine("program.dll"));
        output.Write([.. assembly], CompilationOptions.Default.TargetFramework);

        return await StartAsync(output.AssemblyPath, environment);
    }

    /// <summary>
    /// Asserts that the assembly at <paramref name="assemblyPath"/> passes
    /// <see cref="IlVerifier"/>, runs it with <c>dotnet</c> and returns how it ended.
    /// </summary>
    public static Task<Result> RunAssemblyAsync(string assemblyPath, IReadOnlyDictionary<string, string>? environment = null)
    {
        IlVerifier.AssertVerifies(assemblyPath);
        return StartAsync(assemblyPath, environment);
    }

    private static async Task<Result> StartAsync(string assemblyPath, IReadOnlyDictionary<string, string>? environment)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(assemblyPath);
        foreach (var (name, value) in environment ?? ReadOnlyDictionary<string, string>.Empty)
            startInfo.Environment[name] = value;

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start dotnet.");
        using var timeout = new CancellationTokenSource(Timeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"Program did not exit within {Timeout.TotalSeconds} seconds"));
        }

        return new Result(process.ExitCode, (await output).Replace("\r\n", "\n", StringComparison.Ordinal), await error);
    }
}
