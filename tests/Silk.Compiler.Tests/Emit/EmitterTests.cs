using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Binding;

namespace Silk.Compiler.Tests.Emit;

public sealed class EmitterTests
{
    [Fact]
    public void Emitter_WithEmptyProgram_ProducesNoDiagnostics()
    {
        var globalScope = new GlobalScope();
        var program = new BoundProgram(
            functions: [],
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

    [Fact]
    public void FirstTypeDefinition_IsTheModuleType_SoProgramIsVisibleToOtherLanguages()
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes("func Main() { }")));
        var reader = pe.GetMetadataReader();

        Assert.Equal(
            [("", "<Module>"), ("", "Program")],
            reader.TypeDefinitions.Select(reader.GetTypeDefinition)
                .Select(type => (reader.GetString(type.Namespace), reader.GetString(type.Name))));
        var module = reader.GetTypeDefinition(reader.TypeDefinitions.First());
        Assert.Empty(module.GetMethods());
        Assert.True(module.BaseType.IsNil);
    }

    [Theory]
    [InlineData("when { true -> Print(1) }", nameof(BoundWhenExpression))]
    [InlineData("for i in 1...3 { }", nameof(BoundForRangeStatement))]
    [InlineData("let s = \"n = ${1}\"", nameof(BoundStringTemplateExpression))]
    public void Emitter_RejectsANodeTheLowererRewrites(string body, string nodeType)
    {
        var program = BinderTestHelper.AssertNoDiagnostics($$"""
            func Main() {
            {{body}}
            }
            """);
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var exception = Assert.Throws<UnreachableException>(
                () => new Emitter(program, "test", TargetFramework.Net10).Emit(outputPath));
            Assert.Equal($"'{nodeType}' is not expected after lowering.", exception.Message);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }

    [Fact]
    public void Emitter_RejectsARangeTest()
    {
        // A range test only appears inside a `when`, which the emitter meets first, so
        // it is checked on its own.
        var bound = BinderTestHelper.AssertNoDiagnostics("func Main() { }");
        var main = BinderTestHelper.MainOf(bound);
        var syntax = main.Symbol.Declaration;
        Assert.NotNull(syntax);
        var one = new BoundLiteralExpression(syntax, 1, TypeSymbol.Int);
        var test = new BoundRangeTestExpression(syntax, one, one, one, isInclusive: true, isNegated: false);
        var function = new BoundFunction(main.Symbol, main.Parameters,
            new BoundBlockStatement(syntax, [new BoundExpressionStatement(syntax, test)]), main.Defaults);
        var program = new BoundProgram([function], function, new DiagnosticBag(), bound.GlobalScope);
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var exception = Assert.Throws<UnreachableException>(
                () => new Emitter(program, "test", TargetFramework.Net10).Emit(outputPath));
            Assert.Equal($"'{nameof(BoundRangeTestExpression)}' is not expected after lowering.", exception.Message);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }

    [Fact]
    public void Emitter_RejectsACallWithArgumentsOutOfParameterOrder()
    {
        var program = BinderTestHelper.AssertNoDiagnostics("""
            func Pair(first: Int, second: Int): Int = first - second
            func Main() {
                Pair(second: 1, first: 2)
            }
            """);
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}.dll");

        try
        {
            var exception = Assert.Throws<UnreachableException>(
                () => new Emitter(program, "test", TargetFramework.Net10).Emit(outputPath));
            Assert.Equal("A call to 'Pair' with arguments out of parameter order is not expected after lowering.", exception.Message);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }
}
