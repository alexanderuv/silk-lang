using System.Diagnostics.CodeAnalysis;

namespace Silk.Compiler;

/// <summary>
/// A .NET target framework a compilation can produce an application for, with the assembly
/// reference versions and runtime configuration values that target implies.
/// </summary>
/// <remarks>
/// Every target version the compiler writes comes from this table, both the reference versions
/// the emitter writes and the runtime configuration <see cref="DiskAssemblyOutput"/> writes;
/// nothing else in the compiler spells out a framework version.
/// </remarks>
public sealed class TargetFramework
{
    /// <summary>
    /// .NET 10, the only supported target and the default.
    /// </summary>
    public static TargetFramework Net10 { get; } = new(
        moniker: "net10.0",
        referenceAssemblyVersion: new Version(10, 0, 0, 0),
        runtimeFrameworkName: "Microsoft.NETCore.App",
        runtimeFrameworkVersion: "10.0.0");

    /// <summary>
    /// Every supported target, in the order they are listed to the user.
    /// </summary>
    public static IReadOnlyList<TargetFramework> All { get; } = [Net10];

    private TargetFramework(
        string moniker,
        Version referenceAssemblyVersion,
        string runtimeFrameworkName,
        string runtimeFrameworkVersion)
    {
        Moniker = moniker;
        ReferenceAssemblyVersion = referenceAssemblyVersion;
        RuntimeFrameworkName = runtimeFrameworkName;
        RuntimeFrameworkVersion = runtimeFrameworkVersion;
    }

    /// <summary>
    /// The target framework moniker, such as <c>net10.0</c>, written as the runtime
    /// configuration's <c>tfm</c>.
    /// </summary>
    public string Moniker { get; }

    /// <summary>
    /// The version of the framework assemblies (<c>System.Runtime</c>, <c>System.Console</c>)
    /// the emitted assembly references.
    /// </summary>
    public Version ReferenceAssemblyVersion { get; }

    /// <summary>
    /// The shared framework the runtime configuration asks the host to load.
    /// </summary>
    public string RuntimeFrameworkName { get; }

    /// <summary>
    /// The minimum version of <see cref="RuntimeFrameworkName"/> the runtime configuration asks for.
    /// </summary>
    public string RuntimeFrameworkVersion { get; }

    /// <summary>
    /// Finds the supported target whose moniker is exactly <paramref name="moniker"/>.
    /// </summary>
    /// <returns><see langword="true"/> if <paramref name="moniker"/> names a supported target.</returns>
    public static bool TryParse(string moniker, [NotNullWhen(true)] out TargetFramework? target)
    {
        target = All.FirstOrDefault(t => string.Equals(t.Moniker, moniker, StringComparison.Ordinal));
        return target is not null;
    }

    /// <inheritdoc/>
    public override string ToString() => Moniker;
}
