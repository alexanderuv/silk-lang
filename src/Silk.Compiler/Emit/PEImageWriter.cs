using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace Silk.Compiler.Emit;

/// <summary>
/// Writes a module as a DLL. Its ID and timestamp come from a hash of the content, so the same input always gives the
/// same bytes.
/// </summary>
internal static class PEImageWriter
{
    /// <param name="mvid">Where the ID of the module goes once the content is known.</param>
    public static ImmutableArray<byte> Write(
        MetadataBuilder metadata,
        BlobBuilder ilStream,
        ReservedBlob<GuidHandle> mvid,
        MethodDefinitionHandle entryPoint)
    {
        var peBuilder = new ManagedPEBuilder(
            header: new PEHeaderBuilder(imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            metadataRootBuilder: new MetadataRootBuilder(metadata),
            ilStream: ilStream,
            entryPoint: entryPoint,
            flags: CorFlags.ILOnly,
            deterministicIdProvider: ContentIdFromHash);

        // The ID is also the timestamp in the header.
        var image = new BlobBuilder();
        var contentId = peBuilder.Serialize(image);
        new BlobWriter(mvid.Content).WriteGuid(contentId.Guid);

        return image.ToImmutableArray();
    }

    private static BlobContentId ContentIdFromHash(IEnumerable<Blob> content)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var blob in content)
            hash.AppendData(blob.GetBytes());

        return BlobContentId.FromHash(hash.GetHashAndReset());
    }
}
