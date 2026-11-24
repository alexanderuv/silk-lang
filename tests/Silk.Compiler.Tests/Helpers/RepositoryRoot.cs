namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Locates the repository checkout the tests run from, for tests that read its files.
/// </summary>
internal static class RepositoryRoot
{
    private static readonly Lazy<string> Root = new(Find);

    /// <summary>
    /// The directory that holds <c>Silk.slnx</c>, found by walking up from the test binaries.
    /// </summary>
    public static string Path => Root.Value;

    private static string Find()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir, "Silk.slnx")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir;
    }
}
