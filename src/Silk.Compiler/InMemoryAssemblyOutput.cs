using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Silk.Compiler;

/// <summary>Keeps the assembly in memory instead of writing files.</summary>
public sealed class InMemoryAssemblyOutput : IAssemblyOutput
{
    /// <summary>Whether an assembly has been written.</summary>
    [MemberNotNullWhen(true, nameof(Target))]
    public bool IsWritten => Target is not null;

    /// <summary>The PE image of the assembly, or the default array until there is one.</summary>
    public ImmutableArray<byte> Image { get; private set; }

    /// <summary>The version of .NET that the assembly is for, or <see langword="null"/> until there is one.</summary>
    public TargetFramework? Target { get; private set; }

    /// <inheritdoc/>
    public void Write(ImmutableArray<byte> image, TargetFramework target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (image.IsDefault)
            throw new ArgumentException("The image must be initialized.", nameof(image));

        Image = image;
        Target = target;
    }
}
