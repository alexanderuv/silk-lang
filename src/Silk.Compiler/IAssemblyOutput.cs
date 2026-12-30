using System.Collections.Immutable;

namespace Silk.Compiler;

/// <summary>Where a <see cref="Compilation"/> writes its assembly.</summary>
public interface IAssemblyOutput
{
    /// <summary>
    /// Writes the PE image of an assembly, and what the runtime needs to run it. It is called only after a compilation
    /// without errors.
    /// </summary>
    void Write(ImmutableArray<byte> image, TargetFramework target);
}
