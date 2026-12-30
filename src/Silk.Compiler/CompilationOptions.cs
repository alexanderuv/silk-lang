using System.Collections.Immutable;

namespace Silk.Compiler;

/// <summary>How a <see cref="Compilation"/> creates its assembly.</summary>
/// <param name="TargetFramework">The version of .NET that the assembly is for.</param>
public sealed record CompilationOptions(TargetFramework TargetFramework)
{
    /// <summary>The options that are used when none are given.</summary>
    public static CompilationOptions Default { get; } = new(TargetFramework.Net10);

    /// <summary>The paths of the assemblies that the program references besides those of .NET.</summary>
    public ImmutableArray<string> ReferencePaths { get; init => field = value.IsDefault ? [] : value; } = [];

    /// <summary>
    /// The folders of the .NET installations to search for reference assemblies, in order. Only tests set it: the
    /// default array means the installed ones.
    /// </summary>
    internal ImmutableArray<string> DotNetRoots { get; init; }
}
