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
}
