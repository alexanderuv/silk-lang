using System.Collections.Immutable;

namespace Silk.Compiler;

/// <summary>
/// An <see cref="IAssemblyOutput"/> that writes the assembly to <see cref="AssemblyPath"/> and,
/// beside it, the <c>.runtimeconfig.json</c> that lets <c>dotnet</c> run it.
/// </summary>
public sealed class DiskAssemblyOutput : IAssemblyOutput
{
    /// <summary>
    /// Creates an output that writes the assembly to <paramref name="assemblyPath"/>.
    /// </summary>
    /// <param name="assemblyPath">The path of the assembly; its directory must exist.</param>
    /// <exception cref="ArgumentException"><paramref name="assemblyPath"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="assemblyPath"/> is <see langword="null"/>.</exception>
    public DiskAssemblyOutput(string assemblyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);
        AssemblyPath = assemblyPath;
    }

    /// <summary>
    /// The path of the assembly.
    /// </summary>
    public string AssemblyPath { get; }

    /// <summary>
    /// The path of the runtime configuration: the assembly path with the extension
    /// <c>.runtimeconfig.json</c>.
    /// </summary>
    public string RuntimeConfigPath => Path.ChangeExtension(AssemblyPath, ".runtimeconfig.json");

    /// <inheritdoc/>
    /// <remarks>
    /// If either file cannot be written, both are deleted before the exception propagates, so a
    /// partial output is never mistaken for the result.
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

    /// <summary>
    /// The runtime configuration that asks the host to load the shared framework of <paramref name="target"/>.
    /// </summary>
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

    /// <summary>
    /// Deletes <paramref name="path"/> if it is a file. A file that cannot be deleted is left in
    /// place, so that the original write failure is the one reported.
    /// </summary>
    private static void DeleteIfPossible(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The write has already failed; its exception takes precedence.
        }
    }
}
