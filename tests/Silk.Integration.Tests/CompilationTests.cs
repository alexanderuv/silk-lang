using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

public class CompilationTests
{
    private static string GetFixturePath(string relativePath)
    {
        return Path.Combine(AppContext.BaseDirectory, "fixtures", "e2e", relativePath);
    }

    private static (int exitCode, string output, string error) RunAssembly(string dllPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = dllPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();

        process.WaitForExit(5000);

        return (process.ExitCode, output, error);
    }

    [Fact]
    public void Functions_CompilesAndRuns()
    {
        // Arrange
        var sourcePath = GetFixturePath("functions.silk");
        var sourceText = SourceText.From(File.ReadAllText(sourcePath));
        var outputPath = Path.Combine(Path.GetTempPath(), $"functions_{Guid.NewGuid()}.dll");

        try
        {
            // Act
            var compilation = new Compilation(sourceText, "functions");
            var diagnostics = compilation.Compile(outputPath);

            // Assert - Compilation succeeds
            Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
            Assert.True(File.Exists(outputPath), "Output assembly was not created");

            // Act - Run the assembly
            var (exitCode, output, error) = RunAssembly(outputPath);

            // Assert - Program runs and produces correct output
            Assert.Equal(0, exitCode);
            Assert.Equal("Hi\n", output.Replace("\r\n", "\n"));
            Assert.Empty(error);
        }
        finally
        {
            // Cleanup
            if (File.Exists(outputPath))
                File.Delete(outputPath);

            var runtimeConfigPath = Path.ChangeExtension(outputPath, ".runtimeconfig.json");
            if (File.Exists(runtimeConfigPath))
                File.Delete(runtimeConfigPath);
        }
    }

    [Fact]
    public void Variables_CompilesAndRuns()
    {
        // Arrange
        var sourcePath = GetFixturePath("variables.silk");
        var sourceText = SourceText.From(File.ReadAllText(sourcePath));
        var outputPath = Path.Combine(Path.GetTempPath(), $"variables_{Guid.NewGuid()}.dll");

        try
        {
            // Act
            var compilation = new Compilation(sourceText, "variables");
            var diagnostics = compilation.Compile(outputPath);

            // Assert - Compilation succeeds
            Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
            Assert.True(File.Exists(outputPath), "Output assembly was not created");

            // Act - Run the assembly
            var (exitCode, output, error) = RunAssembly(outputPath);

            // Assert - Program runs and produces correct output
            Assert.Equal(0, exitCode);
            Assert.Equal("Silk\n", output.Replace("\r\n", "\n"));
            Assert.Empty(error);
        }
        finally
        {
            // Cleanup
            if (File.Exists(outputPath))
                File.Delete(outputPath);

            var runtimeConfigPath = Path.ChangeExtension(outputPath, ".runtimeconfig.json");
            if (File.Exists(runtimeConfigPath))
                File.Delete(runtimeConfigPath);
        }
    }

    [Fact]
    public void HelloWorld_CompilesAndRuns()
    {
        // Arrange
        var sourcePath = GetFixturePath("hello-world.silk");
        var sourceText = SourceText.From(File.ReadAllText(sourcePath));
        var outputPath = Path.Combine(Path.GetTempPath(), $"hello-world_{Guid.NewGuid()}.dll");

        try
        {
            // Act
            var compilation = new Compilation(sourceText, "hello-world");
            var diagnostics = compilation.Compile(outputPath);

            // Assert - Compilation succeeds
            Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
            Assert.True(File.Exists(outputPath), "Output assembly was not created");

            // Act - Run the assembly
            var (exitCode, output, error) = RunAssembly(outputPath);

            // Assert - Program runs and produces correct output
            Assert.Equal(0, exitCode);
            Assert.Equal("Hello, World!\n", output.Replace("\r\n", "\n"));
            Assert.Empty(error);
        }
        finally
        {
            // Cleanup
            if (File.Exists(outputPath))
                File.Delete(outputPath);

            // Clean up runtimeconfig.json if created
            var runtimeConfigPath = Path.ChangeExtension(outputPath, ".runtimeconfig.json");
            if (File.Exists(runtimeConfigPath))
                File.Delete(runtimeConfigPath);
        }
    }
    // ---- Helpers for fixture-driven e2e tests ----

    private static void DeleteOutputs(string outputPath)
    {
        if (File.Exists(outputPath))
            File.Delete(outputPath);

        var runtimeConfigPath = Path.ChangeExtension(outputPath, ".runtimeconfig.json");
        if (File.Exists(runtimeConfigPath))
            File.Delete(runtimeConfigPath);
    }

    private static void AssertFixtureRuns(string fixture, string expectedOutput, Action<string>? inspectAssembly = null)
    {
        var sourceText = SourceText.From(File.ReadAllText(GetFixturePath(fixture)));
        var moduleName = Path.GetFileNameWithoutExtension(fixture);
        var outputPath = Path.Combine(Path.GetTempPath(), $"{moduleName}_{Guid.NewGuid()}.dll");

        try
        {
            var diagnostics = new Compilation(sourceText, moduleName).Compile(outputPath);

            Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
            Assert.True(File.Exists(outputPath), "Output assembly was not created");

            inspectAssembly?.Invoke(outputPath);

            var (exitCode, output, error) = RunAssembly(outputPath);

            Assert.Empty(error);
            Assert.Equal(0, exitCode);
            Assert.Equal(expectedOutput, output.Replace("\r\n", "\n"));
        }
        finally
        {
            DeleteOutputs(outputPath);
        }
    }

    private static void AssertFixtureFails(string fixture, DiagnosticDescriptor expected, int line, int column)
    {
        var sourceText = SourceText.From(File.ReadAllText(GetFixturePath(Path.Combine("errors", fixture))));
        var outputPath = Path.Combine(Path.GetTempPath(), $"err_{Guid.NewGuid()}.dll");

        try
        {
            var diagnostics = new Compilation(sourceText, "err").Compile(outputPath);

            Assert.True(diagnostics.HasErrors, "Expected compilation to fail");
            Assert.False(File.Exists(outputPath), "No assembly should be emitted when there are errors");
            Assert.Contains(diagnostics, d =>
                d.Descriptor.Id == expected.Id &&
                sourceText.GetLineAndColumn(d.Span.Start) == (line, column));
        }
        finally
        {
            DeleteOutputs(outputPath);
        }
    }

    // ---- Runtime bugs: parameters, Print(Bool), returns, many locals ----

    [Fact]
    public void Parameters_AreReadableAtRuntime()
    {
        AssertFixtureRuns("parameters.silk", "echo\nanswer\n42\ntrue\n");
    }

    [Fact]
    public void Parameters_HaveNamesInMetadata()
    {
        AssertFixtureRuns("parameters.silk", "echo\nanswer\n42\ntrue\n", dllPath =>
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

            Assert.Equal(new[] { "s" }, names["Echo"]);
            Assert.Equal(new[] { "label", "count", "flag" }, names["Describe"]);
            Assert.Empty(names["Main"]);
        });
    }

    [Fact]
    public void PrintBool_CompilesAndRuns()
    {
        AssertFixtureRuns("print-bool.silk", "true\nfalse\ntrue\n");
    }

    [Fact]
    public void Returns_CompileAndRun()
    {
        AssertFixtureRuns("returns.silk", "7\nhello\ntrue\n5\n9\n");
    }

    [Fact]
    public void ManyLocals_CompileAndRun()
    {
        AssertFixtureRuns("many-locals.silk", "e\n6\na\n");
    }

    [Fact]
    public void ControlFlow_EvaluatesEachOperandOnceInSourceOrder()
    {
        AssertFixtureRuns("control-flow.silk", """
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
        => AssertFixtureFails("print-too-many-args.silk", DiagnosticDescriptors.Binder.WrongArgumentCount, 2, 5);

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
}
