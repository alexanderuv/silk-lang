namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// The C# files of the compiler, for tests that check how it is written.
/// </summary>
internal static class CompilerSources
{
    private static readonly string Root = Path.Combine(RepositoryRoot.Path, "src", "Silk.Compiler");

    /// <summary>
    /// Every file with its text, by its path relative to <c>src/Silk.Compiler</c>, which has <c>/</c> between folders.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Files { get; } = Directory
        .EnumerateFiles(Root, "*.cs", SearchOption.AllDirectories)
        .Select(static file => (File: file, Path: Path.GetRelativePath(Root, file).Replace('\\', '/')))
        .Where(static source => !source.Path.StartsWith("obj/", StringComparison.Ordinal) && !source.Path.StartsWith("bin/", StringComparison.Ordinal))
        .ToDictionary(static source => source.Path, static source => File.ReadAllText(source.File), StringComparer.Ordinal);
}
