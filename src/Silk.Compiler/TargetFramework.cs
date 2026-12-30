using System.Diagnostics.CodeAnalysis;

namespace Silk.Compiler;

/// <summary>
/// A version of .NET that a program can be compiled for. Every version number that the compiler uses is from here.
/// </summary>
public sealed class TargetFramework
{
    /// <summary>.NET 10, the default.</summary>
    public static TargetFramework Net10 { get; } = new(
        moniker: "net10.0",
        version: new Version(10, 0),
        runtimeFrameworkName: "Microsoft.NETCore.App",
        runtimeFrameworkVersion: "10.0.0");

    /// <summary>Every version, in the order they are listed to the user.</summary>
    public static IReadOnlyList<TargetFramework> All { get; } = [Net10];

    private TargetFramework(
        string moniker,
        Version version,
        string runtimeFrameworkName,
        string runtimeFrameworkVersion)
    {
        Moniker = moniker;
        Version = version;
        RuntimeFrameworkName = runtimeFrameworkName;
        RuntimeFrameworkVersion = runtimeFrameworkVersion;
    }

    /// <summary>The name of the target, such as <c>net10.0</c>.</summary>
    public string Moniker { get; }

    /// <summary>
    /// The major and minor version. The compiler reads the reference assemblies of its highest installed patch.
    /// </summary>
    public Version Version { get; }

    /// <summary>The shared framework that <c>dotnet</c> loads to run the program.</summary>
    public string RuntimeFrameworkName { get; }

    /// <summary>The lowest version of the shared framework that the program runs on.</summary>
    public string RuntimeFrameworkVersion { get; }

    /// <summary>Finds a target by its exact name.</summary>
    public static bool TryParse(string moniker, [NotNullWhen(true)] out TargetFramework? target)
    {
        target = All.FirstOrDefault(t => string.Equals(t.Moniker, moniker, StringComparison.Ordinal));
        return target is not null;
    }

    /// <inheritdoc/>
    public override string ToString() => Moniker;
}
