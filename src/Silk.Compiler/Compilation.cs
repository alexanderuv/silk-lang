using System.Collections.Immutable;
using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.Lowering;
using Silk.Compiler.References;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler;

/// <summary>Compiles a source text to an assembly.</summary>
public sealed class Compilation
{
    private readonly SourceText _source;
    private readonly CompilationOptions _options;
    private readonly Func<LoweredProgram, CoreTypes, ImmutableArray<byte>> _emit;

    /// <summary>Creates a compilation with the <see cref="CompilationOptions.Default"/> options.</summary>
    public Compilation(SourceText source, string moduleName)
        : this(source, moduleName, CompilationOptions.Default)
    {
    }

    /// <summary>
    /// Creates a compilation of a source text to an assembly with the name <paramref name="moduleName"/>.
    /// </summary>
    public Compilation(SourceText source, string moduleName, CompilationOptions options)
        : this(source, options, (program, core) => new Emitter(program, moduleName, core).Emit())
    {
    }

    /// <summary>
    /// Creates a compilation whose last phase is <paramref name="emit"/>, which returns the PE image of the assembly.
    /// </summary>
    internal Compilation(SourceText source, CompilationOptions options, Func<LoweredProgram, CoreTypes, ImmutableArray<byte>> emit)
    {
        _source = source;
        _options = options;
        _emit = emit;
    }

    /// <summary>Compiles the source, and writes the assembly if no phase reports an error.</summary>
    /// <remarks>
    /// An unexpected exception of a phase or of <paramref name="output"/> is reported as <c>SILK9001</c>. A cancellation is
    /// not caught.
    /// </remarks>
    /// <returns>The diagnostics of all phases.</returns>
    public DiagnosticBag Compile(IAssemblyOutput output)
    {
        ArgumentNullException.ThrowIfNull(output);

        try
        {
            var (diagnostics, image) = Nesting.RunWithEnoughStack(CompileToImage);
            if (!image.IsDefault)
                output.Write(image, _options.TargetFramework);
            return diagnostics;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var diagnostics = new DiagnosticBag();
            diagnostics.Report(DiagnosticDescriptors.Internal.InternalCompilerError, default, exception.Message);
            return diagnostics;
        }
    }

    /// <summary>Runs the phases, and returns no image if there are errors.</summary>
    private (DiagnosticBag Diagnostics, ImmutableArray<byte> Image) CompileToImage()
    {
        var lexer = new Lexer.Lexer(_source);
        var parser = new Parser(lexer);
        var compilationUnit = parser.Parse();

        // Without the .NET types, only the syntax errors are certain. The same holds after a broken declaration, which
        // may declare any name that the others use.
        var referenceDiagnostics = new DiagnosticBag();
        if (LoadCoreTypes(referenceDiagnostics) is not { } core || compilationUnit.HasBrokenDeclaration)
            return (DiagnosticBag.MergeInSourceOrder(referenceDiagnostics, parser.Diagnostics), default);

        var binder = new Binder(core);
        DiagnosticBag? semanticDiagnostics = null;
        try
        {
            // Also after syntax errors, so that one in a body does not hide the other errors elsewhere.
            var boundProgram = binder.Bind(compilationUnit);

            // Also after errors, for the code that has none.
            var errors = CodeWithErrors.Find(compilationUnit, parser.Diagnostics, boundProgram);
            var flow = FlowAnalysis.Analyze(boundProgram, errors);
            semanticDiagnostics = flow.DiagnosticsWith(boundProgram, errors);

            var diagnostics = DiagnosticBag.MergeInSourceOrder(parser.Diagnostics, semanticDiagnostics);
            if (diagnostics.HasErrors)
                return (diagnostics, default);

            var loweredProgram = Lowerer.Lower(boundProgram, flow.FirstAssignments);

            return (diagnostics, _emit(loweredProgram, core));
        }
        catch (UnreadableReferenceException exception)
        {
            // The members of a type are read when they are first used, so a corrupt one may be found in any phase after
            // parsing.
            exception.ReportTo(referenceDiagnostics);
            return (DiagnosticBag.MergeInSourceOrder(referenceDiagnostics, DiagnosticBag.MergeInSourceOrder(parser.Diagnostics, semanticDiagnostics ?? binder.CollectDiagnostics())), default);
        }
    }

    /// <summary>
    /// Reads the references and finds the types that the compiler needs, or returns <see langword="null"/> after an
    /// error.
    /// </summary>
    private CoreTypes? LoadCoreTypes(DiagnosticBag diagnostics)
    {
        try
        {
            return ReferenceSet.Load(_options, diagnostics) is { } references ? CoreTypes.Load(references, diagnostics) : null;
        }
        catch (UnreadableReferenceException exception)
        {
            exception.ReportTo(diagnostics);
            return null;
        }
    }
}
