using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler;

/// <summary>
/// Orchestrates the compilation pipeline from source to assembly.
/// </summary>
public sealed class Compilation
{
    private readonly SourceText _source;
    private readonly string _moduleName;

    public Compilation(SourceText source, string moduleName)
    {
        _source = source;
        _moduleName = moduleName;
    }

    /// <summary>
    /// Compiles the source to a .NET assembly at the specified path.
    /// </summary>
    /// <returns>The combined diagnostics from all compilation phases.</returns>
    public DiagnosticBag Compile(string outputPath)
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

        if (diagnostics.HasErrors)
            return diagnostics;

        // Phase 3: Emission
        var emitter = new Emitter(boundProgram, _moduleName);
        diagnostics.AddRange(emitter.Emit(outputPath));

        return diagnostics;
    }
}
