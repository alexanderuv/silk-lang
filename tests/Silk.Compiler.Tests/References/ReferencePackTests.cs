using Silk.Compiler.References;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// Which installed reference pack is used for a target.
/// </summary>
public sealed class ReferencePackTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    /// <summary>
    /// Installs a pack holding empty files named <paramref name="files"/> in the .NET root
    /// <paramref name="root"/>, and returns the folder that holds them.
    /// </summary>
    private string Install(string root, string version, string tfm = "net10.0", params string[] files)
    {
        var folder = Path.Combine(_directory.Combine(root), "packs", "Microsoft.NETCore.App.Ref", version, "ref", tfm);
        Directory.CreateDirectory(folder);
        foreach (var file in files)
            File.WriteAllBytes(Path.Combine(folder, file), []);
        return folder;
    }

    private string[] Find(params string[] roots)
        => [.. ReferencePack.FindAssemblies(TargetFramework.Net10, [.. roots.Select(_directory.Combine)])];

    [Fact]
    public void HighestPatch_IsChosen_ByNumberNotByText()
    {
        Install("dotnet", "10.0.9", files: "A.dll");
        var highest = Install("dotnet", "10.0.10", files: "A.dll");

        Assert.Equal([Path.Combine(highest, "A.dll")], Find("dotnet"));
    }

    [Fact]
    public void OtherVersionsOfDotNet_AndPreviews_AreNotChosen()
    {
        Install("dotnet", "9.0.20", tfm: "net9.0", files: "A.dll");
        Install("dotnet", "10.1.0", files: "A.dll");
        Install("dotnet", "11.0.0", files: "A.dll");
        Install("dotnet", "10.0.0-rc.1.25451.107", files: "A.dll");
        Assert.Empty(Find("dotnet"));

        var release = Install("dotnet", "10.0.0", files: "A.dll");
        Assert.Equal([Path.Combine(release, "A.dll")], Find("dotnet"));
    }

    [Fact]
    public void FirstRootThatHasThePack_IsUsed()
    {
        var first = Install("first", "10.0.1", files: "A.dll");
        var second = Install("second", "10.0.2", files: "A.dll");

        Assert.Equal([Path.Combine(first, "A.dll")], Find("first", "second"));
        Assert.Equal([Path.Combine(second, "A.dll")], Find("missing", "second"));
    }

    [Fact]
    public void PackWithoutAssemblies_IsPassedOver()
    {
        Install("dotnet", "10.0.2");
        var older = Install("dotnet", "10.0.1", files: "A.dll");

        Assert.Equal([Path.Combine(older, "A.dll")], Find("dotnet"));
    }

    [Fact]
    public void Assemblies_AreOrderedByName_AndOtherFilesLeftOut()
    {
        var folder = Install("dotnet", "10.0.0", files: ["C.dll", "A.dll", "A.xml", "B.dll"]);

        Assert.Equal(["A.dll", "B.dll", "C.dll"], Find("dotnet").Select(path => Path.GetRelativePath(folder, path)));
    }

    [Fact]
    public void InstalledRoots_AreTheRunningOneAndThenTheConfiguredOne()
    {
        var running = Assert.Single(ReferencePack.GetInstalledRoots(configuredRoot: null));
        var configured = _directory.FullPath;

        Assert.True(Directory.Exists(Path.Combine(running, "shared", "Microsoft.NETCore.App")));
        Assert.Equal([running], ReferencePack.GetInstalledRoots("").ToArray());
        Assert.Equal([running, configured], ReferencePack.GetInstalledRoots(configured).ToArray());
    }

    [Fact]
    public void InstalledRoots_ListOneFolderOnce()
    {
        var running = Assert.Single(ReferencePack.GetInstalledRoots(configuredRoot: null));

        Assert.Equal([running], ReferencePack.GetInstalledRoots(running + Path.DirectorySeparatorChar).ToArray());
    }
}
