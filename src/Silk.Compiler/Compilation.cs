using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.Lowering;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler;

/// <summary>
/// Orchestrates the compilation pipeline from source to assembly.
/// </summary>
public sealed class Compilation
{
    private readonly SourceText _source;
    private readonly Func<LoweredProgram, string, DiagnosticBag> _emit;

    /// <summary>
    /// Creates a compilation of <paramref name="source"/> into an assembly named <paramref name="moduleName"/>,
    /// with <see cref="CompilationOptions.Default"/> options.
    /// </summary>
    public Compilation(SourceText source, string moduleName)
        : this(source, moduleName, CompilationOptions.Default)
    {
    }

    /// <summary>
    /// Creates a compilation of <paramref name="source"/> into an assembly named <paramref name="moduleName"/>,
    /// shaped by <paramref name="options"/>.
    /// </summary>
    public Compilation(SourceText source, string moduleName, CompilationOptions options)
        : this(source, (program, outputPath) =>
            new Emitter(program, moduleName, options.TargetFramework).Emit(outputPath))
    {
    }

    /// <summary>
    /// Creates a compilation whose emission phase is <paramref name="emit"/>, which receives the
    /// lowered program and the output path and returns the emission diagnostics.
    /// </summary>
    internal Compilation(SourceText source, Func<LoweredProgram, string, DiagnosticBag> emit)
    {
        _source = source;
        _emit = emit;
    }

    /// <summary>
    /// Compiles the source to a .NET assembly at the specified path.
    /// </summary>
    /// <remarks>
    /// An unexpected exception thrown by any phase is reported as a single
    /// <c>SILK9001</c> (internal compiler error) diagnostic, and the
    /// assembly at <paramref name="outputPath"/> is deleted. Cancellation is not caught.
    /// </remarks>
    /// <returns>The combined diagnostics from all compilation phases.</returns>
    public DiagnosticBag Compile(string outputPath)
    {
        try
        {
            return CompilePhases(outputPath);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            DeleteOutput(outputPath);

            var diagnostics = new DiagnosticBag();
            diagnostics.Report(DiagnosticDescriptors.Internal.InternalCompilerError, default, exception.Message);
            return diagnostics;
        }
    }

    private DiagnosticBag CompilePhases(string outputPath)
    {
        var diagnostics = new DiagnosticBag();

        // Phase 1: Lexing + Parsing
        var lexer = new Lexer.Lexer(_source);
        var parser = new Parser(lexer);
        var compilationUnit = parser.Parse();
        diagnostics.AddRange(parser.Diagnostics);

        if (diagnostics.HasErrors)
            return diagnostics;

        // Phase 2: Binding
        var binder = new Binder();
        var boundProgram = binder.Bind(compilationUnit);
        diagnostics.AddRange(boundProgram.Diagnostics);

        // Phase 3: Lowering, even after binding errors, so that flow analysis still runs
        var loweredProgram = Lowerer.Lower(boundProgram);

        // Phase 4: Flow analysis, reported with the binder's diagnostics
        diagnostics.AddRange(FlowAnalysis.Analyze(loweredProgram));

        if (diagnostics.HasErrors)
            return diagnostics;

        // Phase 5: Emission
        diagnostics.AddRange(_emit(loweredProgram, outputPath));

        return diagnostics;
    }

    /// <summary>
    /// Deletes the assembly and its runtime configuration after a failed compilation, so that a
    /// partial or stale assembly is never mistaken for the result. A file that cannot be deleted
    /// is left in place, so that the internal compiler error is still reported.
    /// </summary>
    private static void DeleteOutput(string outputPath)
    {
        DeleteIfExists(outputPath);
        DeleteIfExists(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
    }

    private static void DeleteIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The compilation has already failed; the internal compiler error takes precedence.
        }
    }
}
