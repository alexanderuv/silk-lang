using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Security.Cryptography;

namespace Silk.Compiler.References;

/// <summary>What an output assembly records to refer to a reference assembly.</summary>
/// <param name="culture">The culture, empty for a neutral assembly.</param>
/// <param name="publicKeyToken">The public key token, empty for an assembly without a strong name.</param>
internal sealed class AssemblyIdentity(string name, Version version, string culture, ImmutableArray<byte> publicKeyToken)
{
    private const int TokenLength = 8;

    /// <summary>Gets the simple name, such as <c>System.Runtime</c>.</summary>
    public string Name { get; } = name;

    public Version Version { get; } = version;

    public string Culture { get; } = culture;

    public ImmutableArray<byte> PublicKeyToken { get; } = publicKeyToken;

    // System.Reflection.AssemblyName would reject cultures that the running .NET does not have.
    public static AssemblyIdentity Read(MetadataReader reader)
    {
        var definition = reader.GetAssemblyDefinition();
        return new AssemblyIdentity(
            reader.GetString(definition.Name),
            definition.Version,
            reader.GetString(definition.Culture),
            GetPublicKeyToken(reader.GetBlobBytes(definition.PublicKey)));
    }

    // The token is the last 8 bytes of the SHA-1 hash of the key, in reverse order.
    private static ImmutableArray<byte> GetPublicKeyToken(byte[] publicKey)
        => publicKey.Length == 0 ? [] : [.. SHA1.HashData(publicKey).Reverse().Take(TokenLength)];
}
