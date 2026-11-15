using System.Collections.Immutable;

namespace Silk.Compiler.Tests;

public sealed class InMemoryAssemblyOutputTests
{
    private static readonly ImmutableArray<byte> Image = [0x4D, 0x5A, 1, 2, 3];

    [Fact]
    public void New_IsNotWritten()
    {
        var output = new InMemoryAssemblyOutput();

        Assert.False(output.IsWritten);
        Assert.True(output.Image.IsDefault);
        Assert.Null(output.Target);
    }

    [Fact]
    public void Write_KeepsTheImageAndTarget()
    {
        var output = new InMemoryAssemblyOutput();

        output.Write(Image, TargetFramework.Net10);

        Assert.True(output.IsWritten);
        Assert.Equal(Image.ToArray(), output.Image.ToArray());
        Assert.Same(TargetFramework.Net10, output.Target);
    }

    [Fact]
    public void Write_DefaultImage_ThrowsAndKeepsNothing()
    {
        var output = new InMemoryAssemblyOutput();

        Assert.Throws<ArgumentException>("image", () => output.Write(default, TargetFramework.Net10));

        Assert.False(output.IsWritten);
    }

    [Fact]
    public void Write_NullTarget_ThrowsAndKeepsNothing()
    {
        var output = new InMemoryAssemblyOutput();

        Assert.Throws<ArgumentNullException>("target", () => output.Write(Image, null!));

        Assert.False(output.IsWritten);
        Assert.True(output.Image.IsDefault);
    }
}
