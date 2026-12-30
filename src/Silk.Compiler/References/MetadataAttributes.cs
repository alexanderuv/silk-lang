using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>Reads custom attributes.</summary>
internal static class MetadataAttributes
{
    /// <summary>
    /// The key of the <c>[AssemblyMetadata]</c> that every assembly of Silk has. Its value is the version of what
    /// Silk's metadata means.
    /// </summary>
    public const string SilkVersionKey = "Silk.MetadataVersion";

    private const string CompilerServices = "System.Runtime.CompilerServices";

    // The feature that the constructors of a type with required members require.
    private const string RequiredMembers = "RequiredMembers";

    // Marks a named argument of an attribute that sets a property, not a field.
    private const byte PropertyArgument = 0x54;

    public static bool Has(MetadataReader reader, CustomAttributeHandleCollection attributes, string @namespace, string name)
        => Find(reader, attributes, @namespace, name) is not null;

    /// <summary>Reads the only argument, a <c>bool</c>, of an attribute, if there is such an attribute.</summary>
    public static bool? ReadCondition(MetadataReader reader, CustomAttributeHandleCollection attributes, string @namespace, string name)
        => Find(reader, attributes, @namespace, name) is { } attribute ? ReadArguments(reader, attribute).ReadBoolean() : null;

    /// <summary>Gets whether the attributes of an assembly say that Silk emitted it.</summary>
    public static bool HasSilkVersion(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => attributes.Select(reader.GetCustomAttribute).Any(attribute =>
            IsOfType(reader, attribute, "System.Reflection", "AssemblyMetadataAttribute")
            && ReadArguments(reader, attribute).ReadSerializedString() == SilkVersionKey);

    /// <summary>Gets whether the attributes mark a C# <c>params</c> parameter.</summary>
    public static bool HasParams(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, "System", "ParamArrayAttribute") || Has(reader, attributes, CompilerServices, "ParamCollectionAttribute");

    /// <summary>Gets whether the attributes mark a <c>ref struct</c>.</summary>
    public static bool HasByRefLike(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "IsByRefLikeAttribute");

    /// <summary>Gets whether the attributes mark a <c>readonly</c> struct or member of a struct.</summary>
    public static bool HasReadOnly(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "IsReadOnlyAttribute");

    public static bool HasDoesNotReturn(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, "System.Diagnostics.CodeAnalysis", "DoesNotReturnAttribute");

    /// <summary>Gets whether the attributes mark a field that is a C# <c>fixed</c> buffer.</summary>
    public static bool HasFixedBuffer(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "FixedBufferAttribute");

    public static bool HasCompilerGenerated(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "CompilerGeneratedAttribute");

    /// <summary>Gets whether the attributes mark a type that declares <c>required</c> members.</summary>
    public static bool HasRequiredMembers(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "RequiredMemberAttribute");

    /// <summary>
    /// Gets whether the attributes of a parameter that is a reference mark it as <c>in</c> or <c>ref readonly</c>.
    /// </summary>
    public static bool HasReadOnlyReference(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => HasReadOnly(reader, attributes) || Has(reader, attributes, CompilerServices, "RequiresLocationAttribute");

    /// <summary>
    /// Gets whether the attributes mark a constructor that leaves <c>required</c> members to its caller.
    /// </summary>
    public static bool LeavesRequiredMembers(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => RequiresFeature(reader, attributes, static feature => feature == RequiredMembers);

    public static bool RequiresUnknownFeature(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => RequiresFeature(reader, attributes, static feature => feature is not ("RefStructs" or RequiredMembers));

    /// <summary>
    /// Gets whether the attributes mark a C# override that returns a more derived type than the method it overrides.
    /// </summary>
    public static bool HasPreserveBaseOverrides(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "PreserveBaseOverridesAttribute");

    /// <summary>Reads the name that a <c>[DefaultMember]</c> gives the indexers of a type, if there is one.</summary>
    public static string? ReadDefaultMember(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Find(reader, attributes, "System.Reflection", "DefaultMemberAttribute") is { } attribute
            ? ReadArguments(reader, attribute).ReadSerializedString()
            : null;

    /// <summary>
    /// Reads which caller info a parameter asks for, and the name in a <c>[CallerArgumentExpression]</c>. Of several
    /// attributes, the first in this order counts, as in C#. The file is not supported, so it counts as nothing.
    /// </summary>
    public static (CallerInfo Info, string? ArgumentName) ReadCallerInfo(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "CallerLineNumberAttribute") ? (CallerInfo.LineNumber, null)
            : Has(reader, attributes, CompilerServices, "CallerFilePathAttribute") ? (CallerInfo.None, null)
            : Has(reader, attributes, CompilerServices, "CallerMemberNameAttribute") ? (CallerInfo.MemberName, null)
            : Find(reader, attributes, CompilerServices, "CallerArgumentExpressionAttribute") is { } attribute
                ? (CallerInfo.ArgumentExpression, ReadArguments(reader, attribute).ReadSerializedString())
            : (CallerInfo.None, null);

    /// <summary>
    /// Reads the default value of a <c>Decimal</c> or <c>DateTime</c> parameter, which metadata has as an attribute.
    /// </summary>
    /// <returns>The arguments of the constructor that creates the value, or none if there is no attribute.</returns>
    public static ImmutableArray<ConstantValue> ReadConstructorArguments(
        MetadataReader reader, CustomAttributeHandleCollection attributes, TypeSymbol type)
    {
        switch (type)
        {
            case MetadataTypeSymbol { Namespace: "System", MetadataName: "Decimal" }
                when Find(reader, attributes, CompilerServices, "DecimalConstantAttribute") is { } attribute:
                var value = ReadArguments(reader, attribute);
                var scale = value.ReadByte();
                var isNegative = value.ReadByte() != 0;
                var (high, middle, low) = (value.ReadInt32(), value.ReadInt32(), value.ReadInt32());
                return
                [
                    ConstantValue.Create(low),
                    ConstantValue.Create(middle),
                    ConstantValue.Create(high),
                    ConstantValue.Create(isNegative),
                    ConstantValue.CreateFromBoxed(scale),
                ];
            case MetadataTypeSymbol { Namespace: "System", MetadataName: "DateTime" }
                when Find(reader, attributes, CompilerServices, "DateTimeConstantAttribute") is { } attribute:
                return [ConstantValue.Create(ReadArguments(reader, attribute).ReadInt64())];
            default:
                return [];
        }
    }

    public static ImmutableArray<UsageNotice> ReadUsageNotices(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        ImmutableArray<UsageNotice> notices = [];
        foreach (var handle in attributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (IsOfType(reader, attribute, "System", "ObsoleteAttribute"))
                notices = notices.Add(ReadObsolete(reader, attribute));
            else if (IsOfType(reader, attribute, "System.Diagnostics.CodeAnalysis", "ExperimentalAttribute"))
                notices = notices.Add(ReadExperimental(reader, attribute));
        }

        return notices;
    }

    /// <summary>
    /// Reads the <c>[Nullable]</c> that annotates a type and those in it: one value for all of them, or one for each,
    /// outermost first, or none if there is no such attribute.
    /// </summary>
    public static ImmutableArray<byte> ReadNullable(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => ReadNullable(reader, attributes, "NullableAttribute");

    /// <summary>
    /// Reads the <c>[NullableContext]</c>, if there is one. It holds for everything inside that has no annotation of
    /// its own.
    /// </summary>
    public static byte? ReadNullableContext(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => ReadNullable(reader, attributes, "NullableContextAttribute") is [var value, ..] ? value : null;

    private static ImmutableArray<byte> ReadNullable(MetadataReader reader, CustomAttributeHandleCollection attributes, string name)
    {
        foreach (var handle in attributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (!IsOfType(reader, attribute, CompilerServices, name))
                continue;

            var signature = ReadConstructorSignature(reader, attribute);
            _ = signature.ReadCompressedInteger(); // The number of parameters
            _ = signature.ReadSignatureTypeCode(); // The return type
            var isArray = signature.ReadSignatureTypeCode() == SignatureTypeCode.SZArray;

            var value = ReadArguments(reader, attribute);
            return isArray ? [.. value.ReadBytes(Math.Max(value.ReadInt32(), 0))] : [value.ReadByte()];
        }

        return [];
    }

    // The constructors take nothing, a message, or a message and whether a use is an error.
    private static UsageNotice ReadObsolete(MetadataReader reader, CustomAttribute attribute)
    {
        var parameterCount = CountParameters(reader, attribute);
        var value = ReadArguments(reader, attribute);
        var message = parameterCount > 0 ? value.ReadSerializedString() : null;
        var isError = parameterCount > 1 && value.ReadBoolean();
        return new UsageNotice(isError ? UsageNoticeKind.ObsoleteAsError : UsageNoticeKind.Obsolete, message);
    }

    // The constructor takes the diagnostic id.
    private static UsageNotice ReadExperimental(MetadataReader reader, CustomAttribute attribute)
        => new(UsageNoticeKind.Experimental, ReadArguments(reader, attribute).ReadSerializedString());

    /// <summary>Gets a reader at the first argument.</summary>
    private static BlobReader ReadArguments(MetadataReader reader, CustomAttribute attribute)
    {
        var value = reader.GetBlobReader(attribute.Value);
        _ = value.ReadUInt16(); // The prolog
        return value;
    }

    private static int CountParameters(MetadataReader reader, CustomAttribute attribute)
        => ReadConstructorSignature(reader, attribute).ReadCompressedInteger();

    /// <summary>Gets a reader of the signature of the constructor, after its header.</summary>
    private static BlobReader ReadConstructorSignature(MetadataReader reader, CustomAttribute attribute)
    {
        var signature = reader.GetBlobReader(attribute.Constructor.Kind == HandleKind.MethodDefinition
            ? reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).Signature
            : reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Signature);
        _ = signature.ReadSignatureHeader();
        return signature;
    }

    /// <summary>
    /// Gets whether there is a <c>[CompilerFeatureRequired]</c>, not an optional one, for one of the features.
    /// </summary>
    private static bool RequiresFeature(MetadataReader reader, CustomAttributeHandleCollection attributes, Func<string?, bool> isFeature)
    {
        foreach (var handle in attributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (!IsOfType(reader, attribute, CompilerServices, "CompilerFeatureRequiredAttribute"))
                continue;

            var value = ReadArguments(reader, attribute);
            if (isFeature(value.ReadSerializedString()) && !IsOptional(ref value))
                return true;
        }

        return false;
    }

    // 'IsOptional' is the only property of '[CompilerFeatureRequired]' that a named argument can set.
    private static bool IsOptional(ref BlobReader value)
        => value.ReadUInt16() > 0
            && value.ReadByte() == PropertyArgument
            && value.ReadSerializationTypeCode() == SerializationTypeCode.Boolean
            && value.ReadSerializedString() == "IsOptional"
            && value.ReadBoolean();

    private static CustomAttribute? Find(MetadataReader reader, CustomAttributeHandleCollection attributes, string @namespace, string name)
    {
        foreach (var handle in attributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (IsOfType(reader, attribute, @namespace, name))
                return attribute;
        }

        return null;
    }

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
