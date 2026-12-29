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

/// <summary>
/// Orchestrates the compilation pipeline from source to assembly.
/// </summary>
public sealed class Compilation
{
    private readonly SourceText _source;
    private readonly CompilationOptions _options;
    private readonly Func<LoweredProgram, CoreTypes, ImmutableArray<byte>> _emit;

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
        : this(source, options, (program, core) => new Emitter(program, moduleName, core).Emit())
    {
    }

    /// <summary>
    /// Creates a compilation whose emission phase is <paramref name="emit"/>, which receives the
    /// lowered program and the .NET types of the target of <paramref name="options"/>, and returns
    /// the PE image of the assembly.
    /// </summary>
    internal Compilation(SourceText source, CompilationOptions options, Func<LoweredProgram, CoreTypes, ImmutableArray<byte>> emit)
    {
        _source = source;
        _options = options;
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

    /// <summary>
    /// Runs the phases, and returns their diagnostics with the PE image of the assembly, which is
    /// <see langword="default"/> if there are errors.
    /// </summary>
    private (DiagnosticBag Diagnostics, ImmutableArray<byte> Image) CompileToImage()
    {
        // Phase 1: Lexing + Parsing
        var lexer = new Lexer.Lexer(_source);
        var parser = new Parser(lexer);
        var compilationUnit = parser.Parse();

        // The .NET types come from the assemblies the program references. Without them, the
        // syntax errors are all that can be reported with certainty. So they are if a declaration is broken: it may
        // declare any name in the file, so what the names in the others mean is not known.
        var referenceDiagnostics = new DiagnosticBag();
        if (LoadCoreTypes(referenceDiagnostics) is not { } core || compilationUnit.HasBrokenDeclaration)
            return (DiagnosticBag.MergeInSourceOrder(referenceDiagnostics, parser.Diagnostics), default);

        var binder = new Binder(core);
        DiagnosticBag? semanticDiagnostics = null;
        try
        {
            // Phase 2: Binding, even after syntax errors, so that one in the body of a function or type does
            // not hide the semantic errors elsewhere.
            var boundProgram = binder.Bind(compilationUnit);

            // Phase 3: Flow analysis, even after errors, of the code that has none. It is reported with the binder's diagnostics.
            var errors = CodeWithErrors.Find(compilationUnit, parser.Diagnostics, boundProgram);
            var flow = FlowAnalysis.Analyze(boundProgram, errors);
            semanticDiagnostics = flow.DiagnosticsWith(boundProgram, errors);

            var diagnostics = DiagnosticBag.MergeInSourceOrder(parser.Diagnostics, semanticDiagnostics);
            if (diagnostics.HasErrors)
                return (diagnostics, default);

            // Phase 4: Lowering, of a program without errors
            var loweredProgram = Lowerer.Lower(boundProgram, flow.FirstAssignments);

            // Phase 5: Emission, to memory
            return (diagnostics, _emit(loweredProgram, core));
        }
        catch (UnreadableReferenceException exception)
        {
            // The members of a type are read when they are first used, in binding, flow analysis, lowering or
            // emission, so corrupt ones are found only here, and reported with everything found until then.
            exception.ReportTo(referenceDiagnostics);
            return (DiagnosticBag.MergeInSourceOrder(referenceDiagnostics, DiagnosticBag.MergeInSourceOrder(parser.Diagnostics, semanticDiagnostics ?? binder.CollectDiagnostics())), default);
        }
    }

    /// <summary>
    /// Reads the assemblies the program references and finds the types the compiler needs.
    /// </summary>
    /// <returns>The types, or <see langword="null"/> if an error was reported to <paramref name="diagnostics"/>.</returns>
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
