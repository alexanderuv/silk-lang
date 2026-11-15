namespace Silk.Integration.Tests;

/// <summary>
/// A new, empty directory under the system temporary directory, deleted with everything in it
/// when disposed.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory() => Directory.CreateDirectory(Path);

    /// <summary>
    /// The full path of the directory.
    /// </summary>
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"silk_{Guid.NewGuid():N}");

    /// <summary>
    /// The full path of <paramref name="name"/> inside the directory.
    /// </summary>
    public string Combine(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
