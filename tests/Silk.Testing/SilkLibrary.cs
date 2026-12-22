using Silk.Compiler;

namespace Silk.Testing;

/// <summary>
/// An assembly compiled from Silk source, on disk for as long as a test references it. Until Silk
/// can emit libraries it is a program, so its source has a <c>Main</c>, which never runs.
/// </summary>
internal sealed class SilkLibrary : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting there are no errors, as the assembly <paramref name="name"/>.
    /// </summary>
    public SilkLibrary(string name, string source)
    {
        var path = _directory.Combine($"{name}.dll");
        File.WriteAllBytes(path, ProgramRunner.CompileToBytes(source, name));
        Options = CompilationOptions.Default with { ReferencePaths = [path] };
    }

    /// <summary>
    /// Gets the default options with a reference to the assembly.
    /// </summary>
    public CompilationOptions Options { get; }

    public void Dispose() => _directory.Dispose();
}
