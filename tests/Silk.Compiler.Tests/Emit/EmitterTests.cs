using Silk.Compiler.Binding;
using Silk.Compiler.Emit;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Emit;

public class EmitterTests
{
    [Fact]
    public void TypeMapper_Int_MapsToSystemInt32()
    {
        var clrType = TypeMapper.GetClrType(TypeSymbol.Int);

        Assert.Equal(typeof(int), clrType);
    }

    [Fact]
    public void TypeMapper_String_MapsToSystemString()
    {
        var clrType = TypeMapper.GetClrType(TypeSymbol.String);

        Assert.Equal(typeof(string), clrType);
    }

    [Fact]
    public void TypeMapper_Bool_MapsToSystemBoolean()
    {
        var clrType = TypeMapper.GetClrType(TypeSymbol.Bool);

        Assert.Equal(typeof(bool), clrType);
    }

    [Fact]
    public void TypeMapper_Unit_MapsToSystemVoid()
    {
        var clrType = TypeMapper.GetClrType(TypeSymbol.Unit);

        Assert.Equal(typeof(void), clrType);
    }

    [Fact]
    public void TypeMapper_GetTypeName_ReturnsCorrectNames()
    {
        Assert.Equal("System.Int32", TypeMapper.GetTypeName(TypeSymbol.Int));
        Assert.Equal("System.String", TypeMapper.GetTypeName(TypeSymbol.String));
        Assert.Equal("System.Boolean", TypeMapper.GetTypeName(TypeSymbol.Bool));
        Assert.Equal("System.Void", TypeMapper.GetTypeName(TypeSymbol.Unit));
    }

    [Fact]
    public void TypeMapper_UnknownType_Throws()
    {
        // TypeSymbol.Error is an unknown/error type
        Assert.Throws<ArgumentException>(() => TypeMapper.GetClrType(TypeSymbol.Error));
    }

    [Fact]
    public void Emitter_WithEmptyProgram_ProducesNoDiagnostics()
    {
        var globalScope = new GlobalScope();
        var program = new BoundProgram(
            functions: Array.Empty<BoundFunction>(),
            mainFunction: null,
            diagnostics: new Silk.Compiler.Diagnostics.DiagnosticBag(),
            globalScope: globalScope);

        var emitter = new Emitter(program, "test");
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
