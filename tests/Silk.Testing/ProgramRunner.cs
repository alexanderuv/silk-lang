using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.Lowering;
using Silk.Compiler.Text;

namespace Silk.Testing;

/// <summary>
/// The test harness: compiles Silk source to memory through the full pipeline, verifies the
/// assembly with <see cref="IlVerifier"/>, and runs it in this process.
/// </summary>
/// <remarks>
/// Every compilation that succeeds is checked twice on the way: the program reaching the emitter
/// holds only the lowered node set (<see cref="LoweredTree.AssertLowered"/>), and the assembly it
/// emits passes <see cref="IlVerifier.AssertVerifies(byte[], ImmutableArray{string})"/>. A program
/// runs in a <see cref="ProgramLoadContext"/> on a thread of its own, with what it writes to
/// <see cref="Console.Out"/> captured for that run alone. <see cref="ProcessRunner"/> runs
/// programs as processes instead.
/// </remarks>
internal static class ProgramRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How a program run in this process ended.
    /// </summary>
    /// <param name="ExitCode">
    /// The value <c>Main</c> returned when it returns an <c>Int</c>, 0 when it returns nothing,
    /// or <see langword="null"/> when it threw.
    /// </param>
    /// <param name="Output">What the program wrote to stdout, with <c>\n</c> line endings.</param>
    /// <param name="Exception">The exception <c>Main</c> threw, if any.</param>
    /// <param name="Culture">The culture the program ran under.</param>
    public sealed record RunResult(int? ExitCode, string Output, Exception? Exception, CultureInfo Culture);

    /// <summary>
    /// Compiles <paramref name="source"/> as module <paramref name="moduleName"/>, asserting
    /// there are no errors and that the emitted assembly passes <see cref="IlVerifier"/>, and
    /// returns the bytes of the emitted assembly. The options are the default ones unless
    /// <paramref name="options"/> are given.
    /// </summary>
    public static byte[] CompileToBytes(string source, string moduleName = "program", CompilationOptions? options = null)
    {
        options ??= CompilationOptions.Default;
        byte[] assembly = [.. CompileToImage(source, moduleName, options)];
        IlVerifier.AssertVerifies(assembly, options.ReferencePaths);
        return assembly;
    }

    /// <summary>
    /// Compiles <paramref name="source"/> as <see cref="CompileToBytes"/> does, loads the
    /// assembly into a collectible load context, and passes its <c>Program</c> type to
    /// <paramref name="inspect"/>, the way another .NET language sees it. The context is
    /// unloaded afterwards.
    /// </summary>
    public static void WithLoadedProgram(string source, Action<Type> inspect, CompilationOptions? options = null)
    {
        var context = new ProgramLoadContext(options?.ReferencePaths ?? []);
        try
        {
            var assembly = context.LoadImage(CompileToBytes(source, options: options));
            inspect(assembly.GetType("Program", throwOnError: true)!);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// Compiles <paramref name="source"/> as <see cref="CompileToBytes"/> does and runs it in
    /// this process, under <paramref name="culture"/> when one is given.
    /// <paramref name="inspectAssembly"/>, if given, receives the bytes of the assembly that is
    /// run, before it runs.
    /// </summary>
    public static Task<RunResult> RunAsync(
        string source, CultureInfo? culture = null, Action<byte[]>? inspectAssembly = null, CompilationOptions? options = null)
    {
        var assembly = CompileToBytes(source, options: options);
        inspectAssembly?.Invoke(assembly);
        return RunVerifiedAsync(assembly, culture, options?.ReferencePaths ?? []);
    }

    /// <summary>
    /// Asserts that the assembly <paramref name="image"/>, compiled with <paramref name="options"/>, passes
    /// <see cref="IlVerifier"/> and runs it in this process.
    /// </summary>
    public static Task<RunResult> RunImageAsync(ImmutableArray<byte> image, CompilationOptions? options = null)
    {
        byte[] assembly = [.. image];
        var referencePaths = (options ?? CompilationOptions.Default).ReferencePaths;
        IlVerifier.AssertVerifies(assembly, referencePaths);
        return RunVerifiedAsync(assembly, culture: null, referencePaths);
    }

    /// <summary>
    /// Asserts that <paramref name="source"/> compiles, runs to the end of a <c>Main</c> that
    /// returns nothing or 0, and prints exactly <paramref name="expectedOutput"/>.
    /// </summary>
    public static async Task AssertRunsAsync(string source, string expectedOutput, CompilationOptions? options = null)
        => AssertRan(await RunAsync(source, options: options), expectedOutput);

    /// <summary>
    /// Asserts that <paramref name="result"/> is of a program that ran to the end of a <c>Main</c> that
    /// returns nothing or 0, and printed exactly <paramref name="expectedOutput"/>.
    /// </summary>
    public static void AssertRan(RunResult result, string expectedOutput)
    {
        Assert.Null(result.Exception);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(expectedOutput, result.Output);
    }

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting it fails without producing an
    /// assembly, and returns the diagnostics together with the source text for
    /// line/column checks.
    /// </summary>
    public static (DiagnosticBag Diagnostics, SourceText Source) CompileWithErrors(string source, CompilationOptions? options = null)
    {
        var text = SourceText.From(source);
        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(text, "program", options ?? CompilationOptions.Default).Compile(output);
        Assert.True(diagnostics.HasErrors, "Expected compilation to fail");
        Assert.False(output.IsWritten, "No assembly should be emitted when there are errors");
        return (diagnostics, text);
    }

    /// <summary>
    /// Asserts that <paramref name="source"/> fails to compile with exactly
    /// <paramref name="expected"/>, in order, each written <c>id line:column: message</c>.
    /// </summary>
    public static void AssertDiagnostics(string source, params string[] expected)
        => AssertDiagnostics(CompilationOptions.Default, source, expected);

    /// <summary>
    /// Asserts that <paramref name="source"/>, compiled with <paramref name="options"/>, fails
    /// as <see cref="AssertDiagnostics(string, string[])"/> says.
    /// </summary>
    public static void AssertDiagnostics(CompilationOptions options, string source, params string[] expected)
    {
        var (diagnostics, text) = CompileWithErrors(source, options);
        Assert.Equal(expected, diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
        }));
    }

    /// <summary>
    /// Runs every phase of <see cref="Compilation"/> before emission on <paramref name="source"/>,
    /// asserting there are no errors, and returns the lowered program that would be emitted.
    /// </summary>
    public static LoweredProgram Lower(string source)
    {
        LoweredProgram? lowered = null;
        var diagnostics = new Compilation(SourceText.From(source), CompilationOptions.Default, (program, _) =>
        {
            lowered = program;
            return [];
        }).Compile(new InMemoryAssemblyOutput());

        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
        Assert.NotNull(lowered);
        return lowered;
    }

    /// <summary>
    /// Compiles <paramref name="source"/> as <see cref="Compilation"/> does with <paramref name="options"/>,
    /// asserting there are no errors and that the program reaching the emitter holds
    /// only the lowered node set, and returns the PE image of the assembly.
    /// </summary>
    private static ImmutableArray<byte> CompileToImage(string source, string moduleName, CompilationOptions options)
    {
        var output = new InMemoryAssemblyOutput();
        LoweredProgram? emitted = null;
        var diagnostics = new Compilation(SourceText.From(source), options, (program, core) =>
        {
            emitted = program;
            return new Emitter(program, moduleName, core).Emit();
        }).Compile(output);

        // Asserted after compiling: Compilation reports an exception thrown while emitting as
        // an internal compiler error, which would hide the assertion's message.
        if (emitted is not null)
            LoweredTree.AssertLowered(emitted);
        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
        Assert.True(output.IsWritten, "Compilation succeeded without writing an assembly");
        return output.Image;
    }

    /// <summary>
    /// Loads <paramref name="assembly"/>, which has passed <see cref="IlVerifier"/>, into a
    /// <see cref="ProgramLoadContext"/>, runs its entry point on a thread of its own and unloads
    /// the context.
    /// </summary>
    /// <remarks>
    /// A program that does not finish within <see cref="Timeout"/> fails the test and is
    /// abandoned: its background thread keeps running until the test process ends.
    /// </remarks>
    private static async Task<RunResult> RunVerifiedAsync(byte[] assembly, CultureInfo? culture, ImmutableArray<string> referencePaths)
    {
        var context = new ProgramLoadContext(referencePaths);
        try
        {
            var entryPoint = context.LoadImage(assembly).EntryPoint;
            Assert.NotNull(entryPoint);

            var run = new TaskCompletionSource<RunResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                // An exception escaping a raw thread would end the test process.
                try
                {
                    run.SetResult(Invoke(entryPoint, culture));
                }
                catch (Exception exception)
                {
                    run.SetException(exception);
                }
            })
            {
                IsBackground = true,
                Name = "silk-program",
            };
            thread.Start();
            try
            {
                return await run.Task.WaitAsync(Timeout);
            }
            catch (TimeoutException)
            {
                Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"Program did not finish within {Timeout.TotalSeconds} seconds"));
                throw;
            }
        }
        finally
        {
            context.Unload();
        }
    }

    private static RunResult Invoke(MethodInfo entryPoint, CultureInfo? culture)
    {
        if (culture is not null)
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;

        var output = new StringWriter(CultureInfo.InvariantCulture);
        int? exitCode;
        Exception? exception = null;
        using (ConsoleCapture.RedirectTo(output))
        {
            try
            {
                object?[]? arguments = entryPoint.GetParameters().Length == 0 ? null : [Array.Empty<string>()];
                exitCode = entryPoint.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, arguments, culture: null) as int? ?? 0;
            }
            catch (Exception thrown)
            {
                exitCode = null;
                exception = thrown;
            }
        }

        return new RunResult(exitCode, output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal), exception, CultureInfo.CurrentCulture);
    }
}
