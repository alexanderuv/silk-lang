using System.Reflection.Metadata;

namespace Silk.Compiler.References;

/// <summary>
/// Reads the custom attributes that say how a .NET type or member may be used.
/// </summary>
internal static class MetadataAttributes
{
    private const string CompilerServices = "System.Runtime.CompilerServices";

    // The arguments of an attribute that sets one property to a Boolean (ECMA-335 II.23.3).
    private const byte PropertyArgument = 0x54;

    /// <summary>
    /// Gets whether <paramref name="attributes"/> has an attribute of the type
    /// <paramref name="name"/> in <paramref name="namespace"/>.
    /// </summary>
    public static bool Has(MetadataReader reader, CustomAttributeHandleCollection attributes, string @namespace, string name)
    {
        foreach (var handle in attributes)
        {
            if (IsOfType(reader, reader.GetCustomAttribute(handle), @namespace, name))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a C# <c>params</c> parameter.
    /// </summary>
    public static bool HasParams(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, "System", "ParamArrayAttribute") || Has(reader, attributes, CompilerServices, "ParamCollectionAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a <c>ref struct</c>.
    /// </summary>
    public static bool HasByRefLike(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "IsByRefLikeAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> requires a compiler feature that this
    /// compiler does not know, through a <c>[CompilerFeatureRequired]</c> that is not optional.
    /// </summary>
    public static bool RequiresUnknownFeature(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        foreach (var handle in attributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (!IsOfType(reader, attribute, CompilerServices, "CompilerFeatureRequiredAttribute"))
                continue;

            var value = reader.GetBlobReader(attribute.Value);
            _ = value.ReadUInt16(); // The prolog
            var feature = value.ReadSerializedString();
            if (feature is not ("RefStructs" or "RequiredMembers") && !IsOptional(ref value))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Reads whether the named arguments of a <c>[CompilerFeatureRequired]</c> set
    /// <c>IsOptional</c>, the only property it has.
    /// </summary>
    private static bool IsOptional(ref BlobReader value)
        => value.ReadUInt16() > 0
            && value.ReadByte() == PropertyArgument
            && value.ReadSerializationTypeCode() == SerializationTypeCode.Boolean
            && value.ReadSerializedString() == "IsOptional"
            && value.ReadBoolean();

    private static bool IsOfType(MetadataReader reader, CustomAttribute attribute, string @namespace, string name)
    {
        var type = attribute.Constructor.Kind == HandleKind.MethodDefinition
            ? reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()
            : reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
        var (typeNamespace, typeName) = type.Kind switch
        {
            HandleKind.TypeDefinition when reader.GetTypeDefinition((TypeDefinitionHandle)type) is var definition => (definition.Namespace, definition.Name),
            HandleKind.TypeReference when reader.GetTypeReference((TypeReferenceHandle)type) is var reference => (reference.Namespace, reference.Name),
            _ => default,
        };
        return !typeName.IsNil
            && reader.StringComparer.Equals(typeName, name)
            && reader.StringComparer.Equals(typeNamespace, @namespace);
    }
}
