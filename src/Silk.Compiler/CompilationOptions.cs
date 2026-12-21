using System.Collections.Immutable;

namespace Silk.Compiler;

/// <summary>
/// Settings that shape how a <see cref="Compilation"/> produces its assembly.
/// </summary>
/// <param name="TargetFramework">The .NET target framework the assembly is emitted for.</param>
public sealed record CompilationOptions(TargetFramework TargetFramework)
{
    /// <summary>
    /// The options used when none are given: target <see cref="TargetFramework.Net10"/>.
    /// </summary>
    public static CompilationOptions Default { get; } = new(TargetFramework.Net10);

    /// <summary>
    /// The paths of the assemblies the program references besides those of the target framework.
    /// </summary>
    public ImmutableArray<string> ReferencePaths { get; init => field = value.IsDefault ? [] : value; } = [];

    /// <summary>
    /// The roots of the .NET installations to look for the target's reference assemblies in, in
    /// order. The default array means the installed ones, and only tests set another.
    /// </summary>
    internal ImmutableArray<string> DotNetRoots { get; init; }
}
