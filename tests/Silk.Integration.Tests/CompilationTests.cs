using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

public sealed class CompilationTests
{
    private static string GetFixturePath(string relativePath)
    {
        return Path.Combine(AppContext.BaseDirectory, "fixtures", "e2e", relativePath);
    }

    [Fact]
    public async Task Functions_CompilesAndRuns()
    {
        await AssertFixtureRunsAsync("functions.silk", "Hi\n");
    }

    [Fact]
    public async Task Variables_CompilesAndRuns()
    {
        await AssertFixtureRunsAsync("variables.silk", "Silk\n");
    }

    [Fact]
    public async Task HelloWorld_CompilesAndRuns()
    {
        await AssertFixtureRunsAsync("hello-world.silk", "Hello, World!\n");
    }

    // ---- Helpers for fixture-driven e2e tests ----

    /// <summary>
    /// Compiles <paramref name="fixture"/> to disk, as the command line does, passes the path of
    /// the assembly to <paramref name="inspectAssembly"/>, runs it and asserts on its output.
    /// </summary>
    private static async Task AssertFixtureRunsAsync(string fixture, string expectedOutput, Action<string>? inspectAssembly = null)
    {
        var sourceText = SourceText.From(File.ReadAllText(GetFixturePath(fixture)));
        var moduleName = Path.GetFileNameWithoutExtension(fixture);
        using var directory = new TemporaryDirectory();
        var outputPath = directory.Combine($"{moduleName}.dll");

        var diagnostics = new Compilation(sourceText, moduleName).Compile(new DiskAssemblyOutput(outputPath));

        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
        Assert.True(File.Exists(outputPath), "Output assembly was not created");

        inspectAssembly?.Invoke(outputPath);

        var (exitCode, output, error) = await ProgramRunner.RunAssemblyAsync(outputPath);

        Assert.Empty(error);
        Assert.Equal(0, exitCode);
        Assert.Equal(expectedOutput, output);
    }

    private static void AssertFixtureFails(string fixture, DiagnosticDescriptor expected, int line, int column)
    {
        var sourceText = SourceText.From(File.ReadAllText(GetFixturePath(Path.Combine("errors", fixture))));
        var output = new InMemoryAssemblyOutput();

        var diagnostics = new Compilation(sourceText, "err").Compile(output);

        Assert.True(diagnostics.HasErrors, "Expected compilation to fail");
        Assert.False(output.IsWritten, "No assembly should be emitted when there are errors");
        Assert.Contains(diagnostics, d =>
            d.Descriptor.Id == expected.Id &&
            sourceText.GetLineAndColumn(d.Span.Start) == (line, column));
    }

    // ---- Runtime bugs: parameters, Print(Bool), returns, many locals ----

    [Fact]
    public async Task Parameters_AreReadableAtRuntime()
    {
        await AssertFixtureRunsAsync("parameters.silk", "echo\nanswer\n42\ntrue\n");
    }

    [Fact]
    public async Task Parameters_HaveNamesInMetadata()
    {
        await AssertFixtureRunsAsync("parameters.silk", "echo\nanswer\n42\ntrue\n", dllPath =>
        {
            using var stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            var reader = pe.GetMetadataReader();

            var names = new Dictionary<string, string[]>();
            foreach (var handle in reader.MethodDefinitions)
            {
                var method = reader.GetMethodDefinition(handle);
                names[reader.GetString(method.Name)] = method.GetParameters()
                    .Select(p => reader.GetParameter(p))
                    .OrderBy(p => p.SequenceNumber)
                    .Select(p => reader.GetString(p.Name))
                    .ToArray();
            }

            Assert.Equal(["s"], names["Echo"]);
            Assert.Equal(["label", "count", "flag"], names["Describe"]);
            Assert.Empty(names["Main"]);
        });
    }

    [Fact]
    public async Task PrintBool_CompilesAndRuns()
    {
        await AssertFixtureRunsAsync("print-bool.silk", "true\nfalse\ntrue\n");
    }

    [Fact]
    public async Task Returns_CompileAndRun()
    {
        await AssertFixtureRunsAsync("returns.silk", "7\nhello\ntrue\n5\n9\n");
    }

    [Fact]
    public async Task ManyLocals_CompileAndRun()
    {
        await AssertFixtureRunsAsync("many-locals.silk", "e\n6\na\n");
    }

    [Fact]
    public async Task ControlFlow_EvaluatesEachOperandOnceInSourceOrder()
    {
        await AssertFixtureRunsAsync("control-flow.silk", """
            eval start
            eval end
            eval subject
            eval lo
            eval hi
            small 2
            eval subject
            eval lo
            eval hi
            medium
            eval subject
            eval lo
            eval hi
            odd, even, large

            """);
    }

    // ---- Programs that used to compile "successfully" must now be rejected ----

    [Fact]
    public void MissingReturn_FailsToCompile()
        => AssertFixtureFails("missing-return.silk", DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);

    [Fact]
    public void PrintTooManyArguments_FailsToCompile()
        => AssertFixtureFails("print-too-many-args.silk", DiagnosticDescriptors.Binder.TooManyArguments, 2, 16);

    [Fact]
    public void MemberCall_FailsToCompile()
        => AssertFixtureFails("member-call.silk", DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 5);

    [Fact]
    public void DuplicateLocal_FailsToCompile()
        => AssertFixtureFails("duplicate-local.silk", DiagnosticDescriptors.Binder.DuplicateSymbol, 3, 9);

    [Fact]
    public void IntOverflow_FailsToCompile()
        => AssertFixtureFails("int-overflow.silk", DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, 2, 19);

    [Fact]
    public void LocalTypeMismatch_FailsToCompile()
        => AssertFixtureFails("local-type-mismatch.silk", DiagnosticDescriptors.Binder.TypeMismatch, 2, 18);

    [Fact]
    public void MissingMain_FailsToCompile()
        => AssertFixtureFails("missing-main.silk", DiagnosticDescriptors.Binder.MissingMainFunction, 1, 1);

    [Fact]
    public void UndefinedVariable_ReportsRealLocation()
        => AssertFixtureFails("undefined-variable.silk", DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 11);

    [Fact]
    public void BackslashAtEndOfLine_ReportsErrorsOnThatLineOnly()
    {
        var sourceText = SourceText.From("""
            func Main() {
                let s = "a\
                Print(1)
                Print("b")
            }
            """);

        var diagnostics = new Compilation(sourceText, "err").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [
                (DiagnosticDescriptors.Lexer.InvalidEscapeSequence.Id, (2, 15)),
                (DiagnosticDescriptors.Lexer.UnterminatedString.Id, (2, 14)),
            ],
            diagnostics.Select(d => (d.Descriptor.Id, sourceText.GetLineAndColumn(d.Span.Start))));
    }
}
