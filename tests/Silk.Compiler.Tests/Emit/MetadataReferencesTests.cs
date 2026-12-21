using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Emit;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The signatures that references to .NET methods are written with.
/// </summary>
public sealed class MetadataReferencesTests
{
    [Theory]
    [InlineData("System", "Convert", "FromBase64String", "00-01-1D-05-0E")] // byte[] (string)
    [InlineData("System", "Object", "ReferenceEquals", "00-02-02-1C-1C")] // bool (object, object)
    [InlineData("System", "Guid", "NewGuid", "00-00-11-05")] // valuetype Guid (), whose TypeRef is row 1
    [InlineData("System.Globalization", "CultureInfo", "get_InvariantCulture", "00-00-12-05")] // class CultureInfo ()
    [InlineData("System.Text", "StringBuilder", "Clear", "20-00-12-05")] // instance class StringBuilder ()
    public void MethodReference_HasTheSignatureOfTheMethod(string @namespace, string typeName, string methodName, string signature)
    {
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var type = core.References.FindType(@namespace, typeName);
        Assert.NotNull(type);
        var metadata = new MetadataBuilder();

        var target = new MetadataReferences(metadata, core).GetMethodReference(Assert.Single(type.Methods, method => method.Name == methodName));

        Assert.Equal(signature, SignatureOf(metadata, target.Method));
    }

    /// <summary>
    /// Returns the bytes of the signature of the only MemberRef in <paramref name="metadata"/>.
    /// </summary>
    private static string SignatureOf(MetadataBuilder metadata, EntityHandle method)
    {
        metadata.AddModule(0, metadata.GetOrAddString("test"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        var image = new BlobBuilder();
        new MetadataRootBuilder(metadata).Serialize(image, methodBodyStreamRva: 0, mappedFieldDataStreamRva: 0);
        using var provider = MetadataReaderProvider.FromMetadataImage(image.ToImmutableArray());
        var reader = provider.GetMetadataReader();
        return BitConverter.ToString(reader.GetBlobBytes(reader.GetMemberReference((MemberReferenceHandle)method).Signature));
    }
}
