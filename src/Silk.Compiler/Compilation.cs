using System.Collections.Immutable;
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
    private readonly TargetFramework _target;
    private readonly Func<LoweredProgram, ImmutableArray<byte>> _emit;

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
        : this(source, options, program => new Emitter(program, moduleName, options.TargetFramework).Emit())
    {
    }

    /// <summary>
    /// Creates a compilation whose emission phase is <paramref name="emit"/>, which receives the
    /// lowered program and returns the PE image of the assembly for the target of <paramref name="options"/>.
    /// </summary>
    internal Compilation(SourceText source, CompilationOptions options, Func<LoweredProgram, ImmutableArray<byte>> emit)
    {
        _source = source;
        _target = options.TargetFramework;
        _emit = emit;
    }

    /// <summary>
    /// Compiles the source and, if no phase reports an error, writes the assembly to <paramref name="output"/>.
    /// </summary>
    /// <remarks>
    /// A failed compilation writes nothing to <paramref name="output"/>. An unexpected exception
    /// thrown by any phase, or by <paramref name="output"/>, is reported as a single <c>SILK9001</c>
    /// (internal compiler error) diagnostic. Cancellation is not caught.
    /// </remarks>
    /// <param name="output">Where the assembly is written.</param>
    /// <returns>The combined diagnostics from all compilation phases.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    public DiagnosticBag Compile(IAssemblyOutput output)
    {
        ArgumentNullException.ThrowIfNull(output);

        try
        {
            return CompilePhases(output);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var diagnostics = new DiagnosticBag();
            diagnostics.Report(DiagnosticDescriptors.Internal.InternalCompilerError, default, exception.Message);
            return diagnostics;
        }
    }

    private DiagnosticBag CompilePhases(IAssemblyOutput output)
    {
        // Phase 1: Lexing + Parsing
        var lexer = new Lexer.Lexer(_source);
        var parser = new Parser(lexer);
        var compilationUnit = parser.Parse();

        // Phase 2: Binding, even after syntax errors, so one syntax error does not hide the
        // semantic errors elsewhere. Of the error nodes the parser built, the binder takes
        // only the names they declared, typed Error.
        var binder = new Binder();
        var boundProgram = binder.Bind(compilationUnit);
        var semanticDiagnostics = new DiagnosticBag();
        semanticDiagnostics.AddRange(boundProgram.Diagnostics);

        // Phase 3: Lowering, even after errors, so that flow analysis still runs
        var loweredProgram = Lowerer.Lower(boundProgram);

        // Phase 4: Flow analysis, reported with the binder's diagnostics
        semanticDiagnostics.AddRange(FlowAnalysis.Analyze(loweredProgram));

        var diagnostics = DiagnosticBag.MergeInSourceOrder(parser.Diagnostics, semanticDiagnostics);
        if (diagnostics.HasErrors)
            return diagnostics;

        // Phase 5: Emission, to memory, then the one write of the output
        output.Write(_emit(loweredProgram), _target);

        return diagnostics;
    }
}
