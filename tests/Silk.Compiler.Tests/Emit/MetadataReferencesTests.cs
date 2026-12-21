using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Emit;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The signatures that references to .NET methods are written with, and what calling them does to the stack.
/// </summary>
public sealed class MetadataReferencesTests
{
    [Theory]
    [InlineData("System", "Convert", "FromBase64String", "00-01-1D-05-0E", 1, true)] // byte[] (string)
    [InlineData("System", "Object", "ReferenceEquals", "00-02-02-1C-1C", 2, true)] // bool (object, object)
    [InlineData("System", "Guid", "NewGuid", "00-00-11-05", 0, true)] // valuetype Guid (), whose TypeRef is row 1
    [InlineData("System.Globalization", "CultureInfo", "get_InvariantCulture", "00-00-12-05", 0, true)] // class CultureInfo ()
    [InlineData("System.Text", "StringBuilder", "Clear", "20-00-12-05", 1, true)] // instance class StringBuilder ()
    [InlineData("System", "Console", "Clear", "00-00-01", 0, false)] // void ()
    public void MethodReference_HasTheSignatureAndStackEffectOfTheMethod(
        string @namespace, string typeName, string methodName, string signature, int popped, bool returnsValue)
    {
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var type = core.References.FindType(@namespace, typeName);
        Assert.NotNull(type);
        var metadata = new MetadataBuilder();

        var target = new MetadataReferences(metadata, core).GetMethodReference(Assert.Single(type.Methods, method => method.Name == methodName));

        Assert.Equal(signature, SignatureOf(metadata, target.Method));
        Assert.Equal(popped, target.ParameterCount);
        Assert.Equal(returnsValue, target.ReturnsValue);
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
