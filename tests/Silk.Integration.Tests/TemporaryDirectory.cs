namespace Silk.Integration.Tests;

/// <summary>
/// A new, empty directory under the system temporary directory, deleted with everything in it
/// when disposed.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory() => Directory.CreateDirectory(FullPath);

    /// <summary>
    /// The full path of the directory.
    /// </summary>
    public string FullPath { get; } = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}");

    /// <summary>
    /// The full path of <paramref name="name"/> inside the directory.
    /// </summary>
    public string Combine(string name) => Path.Combine(FullPath, name);

    public void Dispose() => Directory.Delete(FullPath, recursive: true);
}
