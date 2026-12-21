using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;

namespace Silk.Testing;

/// <summary>
/// The reference assemblies tests compile against, and copies of them a test can change.
/// </summary>
internal static class TestReferences
{
    // The types of a reference set are read when they are first used, which is not safe from two
    // threads at once, and loading a set for every test would be slow.
    private static readonly ThreadLocal<CoreTypes> CoreOfThread = new(static () => LoadCore(CompilationOptions.Default));

    /// <summary>
    /// Gets the .NET types of the default compilation options, to bind with. A test must not
    /// use them from another thread, or after an <see langword="await"/>.
    /// </summary>
    public static CoreTypes Core => CoreOfThread.Value ?? throw new InvalidOperationException("The factory returns a value.");

    /// <summary>
    /// Gets the default options with a reference to <c>Silk.TestLibrary</c>, a C# library.
    /// </summary>
    public static CompilationOptions WithLibrary { get; } = CompilationOptions.Default with
    {
        ReferencePaths = [typeof(Library).Assembly.Location],
    };

    /// <summary>
    /// Reads the assemblies a compilation with <paramref name="options"/> references, asserting
    /// there are no errors, and finds the types the compiler needs in them.
    /// </summary>
    public static CoreTypes LoadCore(CompilationOptions options)
    {
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(options, diagnostics);
        Assert.Empty(diagnostics);
        Assert.NotNull(references);
        var core = CoreTypes.Load(references, diagnostics);
        Assert.Empty(diagnostics);
        Assert.NotNull(core);
        return core;
    }

    /// <summary>
    /// Copies the installed reference pack of .NET 10 to a .NET root at <paramref name="root"/>,
    /// as version <paramref name="version"/>.
    /// </summary>
    /// <returns>The folder that holds the copied assemblies.</returns>
    public static string CopyPackTo(string root, string version = "10.0.0")
    {
        var target = TargetFramework.Net10;
        var directory = Path.Combine(ReferencePack.GetFolder(root, target), version, "ref", target.Moniker);
        Directory.CreateDirectory(directory);
        foreach (var path in ReferencePack.FindAssemblies(target, ReferencePack.GetInstalledRoots(configuredRoot: null)))
            File.Copy(path, Path.Combine(directory, Path.GetFileName(path)));
        return directory;
    }
}
