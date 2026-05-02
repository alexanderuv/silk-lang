using System.Diagnostics;
using Silk.Compiler;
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
}
