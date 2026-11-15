using System.Collections.Immutable;

namespace Silk.Compiler;

/// <summary>
/// Where a <see cref="Compilation"/> puts the assembly it produces.
/// </summary>
/// <remarks>
/// A compilation calls <see cref="Write"/> at most once, and only after every phase has
/// succeeded, so a failed compilation writes nothing.
/// </remarks>
public interface IAssemblyOutput
{
    /// <summary>
    /// Writes the assembly whose PE image is <paramref name="image"/>, together with whatever
    /// the runtime host needs to run it on <paramref name="target"/>.
    /// </summary>
    void Write(ImmutableArray<byte> image, TargetFramework target);
}
