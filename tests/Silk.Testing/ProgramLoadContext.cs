using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;

namespace Silk.Testing;

/// <summary>
/// The collectible load context of one compiled assembly.
/// </summary>
internal sealed class ProgramLoadContext : AssemblyLoadContext
{
    /// <summary>
    /// Creates a context that loads an assembly the tests do not have themselves from
    /// <paramref name="referencePaths"/>.
    /// </summary>
    public ProgramLoadContext(ImmutableArray<string> referencePaths) : base("silk-program", isCollectible: true)
        => Resolving += (_, name) => referencePaths.FirstOrDefault(path => Path.GetFileNameWithoutExtension(path) == name.Name) is { } path
            ? LoadImage(File.ReadAllBytes(path))
            : null;

    /// <summary>
    /// Loads the assembly whose file has the bytes <paramref name="image"/>.
    /// </summary>
    public Assembly LoadImage(byte[] image) => LoadFromStream(new MemoryStream(image));
}
