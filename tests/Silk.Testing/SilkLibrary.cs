using Silk.Compiler;

namespace Silk.Testing;

/// <summary>
/// An assembly compiled from Silk source, on disk for as long as a test references it. Until Silk
/// can emit libraries it is a program, so its source has a <c>Main</c>, which never runs.
/// </summary>
internal sealed class SilkLibrary : IDisposable
{
    private readonly TemporaryDirectory _directory;

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting there are no errors, as the assembly <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The name of the assembly.</param>
    /// <param name="source">The source.</param>
    /// <param name="options">The options to compile it with, or <see langword="null"/> for the default ones.</param>
    public SilkLibrary(string name, string source, CompilationOptions? options = null)
    {
        // A constructor that throws is not disposed, so there is no directory until the source has compiled.
        var assembly = ProgramRunner.CompileToBytes(source, name, options);
        _directory = new TemporaryDirectory();
        var path = _directory.Combine($"{name}.dll");
        File.WriteAllBytes(path, assembly);
        Options = (options ?? CompilationOptions.Default) with { ReferencePaths = [.. options?.ReferencePaths ?? [], path] };
    }

    /// <summary>
    /// Gets the options that the assembly was compiled with, and a reference to it.
    /// </summary>
    public CompilationOptions Options { get; }

    public void Dispose() => _directory.Dispose();
}
