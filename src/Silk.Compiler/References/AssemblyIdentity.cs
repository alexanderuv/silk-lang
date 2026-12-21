using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Security.Cryptography;

namespace Silk.Compiler.References;

/// <summary>
/// What an output assembly records to refer to a reference assembly.
/// </summary>
/// <param name="name">The simple name, such as <c>System.Runtime</c>.</param>
/// <param name="version">The version.</param>
/// <param name="culture">The culture, empty for a neutral assembly.</param>
/// <param name="publicKeyToken">The public key token, empty for an assembly without a strong name.</param>
internal sealed class AssemblyIdentity(string name, Version version, string culture, ImmutableArray<byte> publicKeyToken)
{
    private const int TokenLength = 8;

    /// <summary>Gets the simple name, such as <c>System.Runtime</c>.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the version.</summary>
    public Version Version { get; } = version;

    /// <summary>Gets the culture, empty for a neutral assembly.</summary>
    public string Culture { get; } = culture;

    /// <summary>Gets the public key token, empty for an assembly without a strong name.</summary>
    public ImmutableArray<byte> PublicKeyToken { get; } = publicKeyToken;

    /// <summary>
    /// Reads the identity of the assembly <paramref name="reader"/> reads.
    /// </summary>
    /// <remarks>
    /// <see cref="System.Reflection.AssemblyName"/> is not used: it rejects cultures that the
    /// running .NET does not have, and has none in invariant globalization mode.
    /// </remarks>
    public static AssemblyIdentity Read(MetadataReader reader)
    {
        var definition = reader.GetAssemblyDefinition();
        return new AssemblyIdentity(
            reader.GetString(definition.Name),
            definition.Version,
            reader.GetString(definition.Culture),
            GetPublicKeyToken(reader.GetBlobBytes(definition.PublicKey)));
    }

    /// <summary>
    /// The token of a public key is the last 8 bytes of its SHA-1 hash, in reverse order
    /// (ECMA-335 II.6.3).
    /// </summary>
    private static ImmutableArray<byte> GetPublicKeyToken(byte[] publicKey)
        => publicKey.Length == 0 ? [] : [.. SHA1.HashData(publicKey).Reverse().Take(TokenLength)];
}
