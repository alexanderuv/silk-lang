using Silk.Compiler.Binding;
using Silk.Compiler.Emit;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Emit;

public class EmitterTests
{
    [Fact]
    public void Emitter_WithEmptyProgram_ProducesNoDiagnostics()
    {
        var globalScope = new GlobalScope();
        var program = new BoundProgram(
            functions: Array.Empty<BoundFunction>(),
            mainFunction: null,
            diagnostics: new Silk.Compiler.Diagnostics.DiagnosticBag(),
            globalScope: globalScope);

        var emitter = new Emitter(program, "test", TargetFramework.Net10);
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var diagnostics = emitter.Emit(outputPath);

            // For now, emitter stub should produce no diagnostics
            Assert.False(diagnostics.HasErrors);
        }
        finally
        {
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }
    }
}
