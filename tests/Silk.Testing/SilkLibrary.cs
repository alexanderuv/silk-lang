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
        : this(name, ProgramRunner.CompileToBytes(source, name, options), options)
    {
    }

    // A constructor that throws is not disposed, so there is no directory until the source has compiled.
    private SilkLibrary(string name, byte[] assembly, CompilationOptions? options)
    {
        _directory = new TemporaryDirectory();
        var path = _directory.Combine($"{name}.dll");
        File.WriteAllBytes(path, assembly);
        Options = (options ?? CompilationOptions.Default) with { ReferencePaths = [.. options?.ReferencePaths ?? [], path] };
    }

    /// <summary>
    /// Compiles <paramref name="source"/> as the constructor does, but without what tells the compiler that the assembly is one
    /// of Silk, so that it reads the assembly like one in C#.
    /// </summary>
    /// <inheritdoc cref="SilkLibrary(string, string, CompilationOptions)" path="/param"/>
    public static SilkLibrary OfAnotherLanguage(string name, string source, CompilationOptions? options = null)
        => OfAnotherLanguage(name, ProgramRunner.CompileToBytes(source, name, options), options);

    /// <summary>
    /// Does the same with <paramref name="assembly"/>, which a Silk compiler emitted.
    /// </summary>
    public static SilkLibrary OfAnotherLanguage(string name, byte[] assembly, CompilationOptions? options = null)
    {
        var key = assembly.AsSpan().IndexOf("Silk.MetadataVersion"u8);
        Assert.NotEqual(-1, key);
        assembly[key] = (byte)'X';
        return new SilkLibrary(name, assembly, options);
    }

    /// <summary>
    /// Gets the options that the assembly was compiled with, and a reference to it.
    /// </summary>
    public CompilationOptions Options { get; }

    public void Dispose() => _directory.Dispose();
}
