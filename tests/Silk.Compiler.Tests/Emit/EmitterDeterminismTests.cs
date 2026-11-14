using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The module version ID and PE timestamp are derived from the emitted image.
/// </summary>
public sealed class EmitterDeterminismTests
{
    [Fact]
    public void MvidAndTimestamp_AreTheSha256ContentIdOfTheImage()
    {
        var image = ILReader.CompileToBytes("func Main() { Print(\"hi\") }");

        using var pe = new PEReader(new MemoryStream(image));
        var reader = pe.GetMetadataReader();
        var mvidHandle = reader.GetModuleDefinition().Mvid;
        var mvid = reader.GetGuid(mvidHandle);
        var stamp = pe.PEHeaders.CoffHeader.TimeDateStamp;

        // The content ID is computed with both fields still blank.
        var blanked = (byte[])image.Clone();
        var mvidOffset = pe.PEHeaders.MetadataStartOffset
            + reader.GetHeapMetadataOffset(HeapIndex.Guid)
            + (MetadataTokens.GetHeapOffset(mvidHandle) - 1) * 16;
        Array.Clear(blanked, mvidOffset, 16);
        BinaryPrimitives.WriteInt32LittleEndian(blanked.AsSpan(pe.PEHeaders.CoffHeaderStartOffset + 4), 0);

        var expected = BlobContentId.FromHash(SHA256.HashData(blanked));

        Assert.Equal(expected.Guid, mvid);
        Assert.Equal(expected.Stamp, unchecked((uint)stamp));
    }
}
