using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace Silk.Compiler.Emit;

/// <summary>
/// Serializes a module's metadata and IL into the in-memory PE image of a DLL.
/// </summary>
/// <remarks>
/// The image is deterministic: its module version ID and PE timestamp are derived from
/// a SHA-256 hash of its content, so the same input always produces the same bytes.
/// </remarks>
internal static class PEImageWriter
{
    /// <summary>
    /// Serializes the image.
    /// </summary>
    /// <param name="metadata">The module's metadata.</param>
    /// <param name="ilStream">The module's IL stream.</param>
    /// <param name="mvid">The module version ID reserved in the GUID heap, written once the image's content is known.</param>
    /// <param name="entryPoint">The entry point, or a nil handle for none.</param>
    /// <returns>The PE image.</returns>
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

        // The content ID also sets the PE header timestamp.
        var image = new BlobBuilder();
        var contentId = peBuilder.Serialize(image);
        new BlobWriter(mvid.Content).WriteGuid(contentId.Guid);

        return image.ToImmutableArray();
    }

    /// <summary>
    /// Derives the module version ID and PE timestamp from a SHA-256 hash of the image.
    /// </summary>
    private static BlobContentId ContentIdFromHash(IEnumerable<Blob> content)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var blob in content)
            hash.AppendData(blob.GetBytes());

        return BlobContentId.FromHash(hash.GetHashAndReset());
    }
}
