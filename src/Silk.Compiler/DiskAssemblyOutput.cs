using System.Collections.Immutable;

namespace Silk.Compiler;

/// <summary>
/// Writes the assembly to a file and, beside it, the <c>.runtimeconfig.json</c> that <c>dotnet</c> needs to run it.
/// </summary>
public sealed class DiskAssemblyOutput : IAssemblyOutput
{
    /// <summary>Creates an output for a path whose directory must exist.</summary>
    public DiskAssemblyOutput(string assemblyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);
        AssemblyPath = assemblyPath;
    }

    /// <summary>The path of the assembly.</summary>
    public string AssemblyPath { get; }

    /// <summary>The path of the <c>.runtimeconfig.json</c>.</summary>
    public string RuntimeConfigPath => Path.ChangeExtension(AssemblyPath, ".runtimeconfig.json");

    /// <inheritdoc/>
    /// <remarks>
    /// If either file can't be written, both are deleted, so that nobody takes a part for the result.
    /// </remarks>
    public void Write(ImmutableArray<byte> image, TargetFramework target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (image.IsDefault)
            throw new ArgumentException("The image must be initialized.", nameof(image));

        try
        {
            File.WriteAllBytes(AssemblyPath, image.AsSpan());
            File.WriteAllText(RuntimeConfigPath, RuntimeConfig(target));
        }
        catch
        {
            DeleteIfPossible(AssemblyPath);
            DeleteIfPossible(RuntimeConfigPath);
            throw;
        }
    }

    private static string RuntimeConfig(TargetFramework target) => $$"""
        {
          "runtimeOptions": {
            "tfm": "{{target.Moniker}}",
            "framework": {
              "name": "{{target.RuntimeFrameworkName}}",
              "version": "{{target.RuntimeFrameworkVersion}}"
            }
          }
        }
        """;

    /// <summary>Deletes a file if it can. If not, the error of the write is still the one to report.</summary>
    private static void DeleteIfPossible(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The write has already failed.
        }
    }
}
