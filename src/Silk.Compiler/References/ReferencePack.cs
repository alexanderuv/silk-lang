using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Silk.Compiler.References;

/// <summary>
/// Finds the reference pack of a target framework in a .NET installation:
/// <c>&lt;dotnet root&gt;/packs/Microsoft.NETCore.App.Ref/&lt;version&gt;/ref/&lt;tfm&gt;/*.dll</c>.
/// </summary>
internal static class ReferencePack
{
    /// <summary>
    /// Gets the roots of the .NET installations to search, in order: the one the running
    /// runtime belongs to, then <paramref name="configuredRoot"/>.
    /// </summary>
    /// <param name="configuredRoot">The value of <c>DOTNET_ROOT</c>, or <see langword="null"/> if it is not set.</param>
    public static ImmutableArray<string> GetInstalledRoots(string? configuredRoot)
    {
        // The runtime is in <dotnet root>/shared/Microsoft.NETCore.App/<version>/
        var runningRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        return string.IsNullOrEmpty(configuredRoot)
            ? [runningRoot]
            : [.. new[] { runningRoot, Path.TrimEndingDirectorySeparator(Path.GetFullPath(configuredRoot)) }.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Gets the folder under <paramref name="root"/> that holds the installed versions of the
    /// reference pack of <paramref name="target"/>.
    /// </summary>
    public static string GetFolder(string root, TargetFramework target)
        => Path.Combine(root, "packs", $"{target.RuntimeFrameworkName}.Ref");

    /// <summary>
    /// Finds the reference assemblies of <paramref name="target"/>, in the first of
    /// <paramref name="roots"/> that has any, choosing the highest patch installed there.
    /// Preview versions are not considered.
    /// </summary>
    /// <returns>
    /// The paths of the assemblies, ordered by file name so that the order does not depend on
    /// the file system, or an empty array when no root has the pack.
    /// </returns>
    public static ImmutableArray<string> FindAssemblies(TargetFramework target, ImmutableArray<string> roots)
    {
        // A folder that cannot be read is passed over, as if it did not exist, so a lower patch
        // or a later root is used instead.
        var accessible = new EnumerationOptions();
        foreach (var root in roots)
        {
            var folder = GetFolder(root, target);
            if (!Directory.Exists(folder))
                continue;

            var assemblies = Directory.EnumerateDirectories(folder, "*", accessible)
                .Select(static directory => (Path: directory, Version: Version.TryParse(Path.GetFileName(directory), out var version) ? version : null))
                .Where(pack => pack.Version is { } version && version.Major == target.Version.Major && version.Minor == target.Version.Minor)
                .OrderByDescending(static pack => pack.Version)
                .Select(pack => Path.Combine(pack.Path, "ref", target.Moniker))
                .Where(Directory.Exists)
                .Select(directory => Directory.GetFiles(directory, "*.dll", accessible))
                .FirstOrDefault(static files => files.Length > 0);
            if (assemblies is not null)
                return [.. assemblies.OrderBy(Path.GetFileName, StringComparer.Ordinal)];
        }

        return [];
    }
}
