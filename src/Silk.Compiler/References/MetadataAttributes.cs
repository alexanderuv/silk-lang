using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Reads the custom attributes that say how a .NET type or member may be used.
/// </summary>
internal static class MetadataAttributes
{
    /// <summary>
    /// The key of the <c>[AssemblyMetadata]</c> that every assembly of Silk has, whose value is the
    /// version of what Silk's metadata means (runtime semantics 11.4).
    /// </summary>
    public const string SilkVersionKey = "Silk.MetadataVersion";

    private const string CompilerServices = "System.Runtime.CompilerServices";

    // The feature that the constructors of a type with required members require.
    private const string RequiredMembers = "RequiredMembers";

    // The arguments of an attribute that sets one property to a Boolean (ECMA-335 II.23.3).
    private const byte PropertyArgument = 0x54;

    /// <summary>
    /// Gets whether <paramref name="attributes"/> has an attribute of the type
    /// <paramref name="name"/> in <paramref name="namespace"/>.
    /// </summary>
    public static bool Has(MetadataReader reader, CustomAttributeHandleCollection attributes, string @namespace, string name)
        => Find(reader, attributes, @namespace, name) is not null;

    /// <summary>
    /// Reads the only argument, a <c>bool</c>, of the attribute of the type <paramref name="name"/> in <paramref name="namespace"/>.
    /// </summary>
    /// <returns>The argument, or <see langword="null"/> if there is no such attribute.</returns>
    public static bool? ReadCondition(MetadataReader reader, CustomAttributeHandleCollection attributes, string @namespace, string name)
        => Find(reader, attributes, @namespace, name) is { } attribute ? ReadArguments(reader, attribute).ReadBoolean() : null;

    /// <summary>
    /// Gets whether <paramref name="attributes"/>, those of an assembly, says that Silk emitted it,
    /// with an <c>[AssemblyMetadata]</c> whose key is <see cref="SilkVersionKey"/>.
    /// </summary>
    public static bool HasSilkVersion(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => attributes.Select(reader.GetCustomAttribute).Any(attribute =>
            IsOfType(reader, attribute, "System.Reflection", "AssemblyMetadataAttribute")
            && ReadArguments(reader, attribute).ReadSerializedString() == SilkVersionKey);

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
    /// Gets whether <paramref name="attributes"/> marks a struct, or a member of one, that does
    /// not change the struct.
    /// </summary>
    public static bool HasReadOnly(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "IsReadOnlyAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a method that never returns.
    /// </summary>
    public static bool HasDoesNotReturn(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, "System.Diagnostics.CodeAnalysis", "DoesNotReturnAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a field that is a C# <c>fixed</c> buffer.
    /// </summary>
    public static bool HasFixedBuffer(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "FixedBufferAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks what the compiler generates and the program does not declare.
    /// </summary>
    public static bool HasCompilerGenerated(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "CompilerGeneratedAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a type that declares <c>required</c> members.
    /// </summary>
    public static bool HasRequiredMembers(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "RequiredMemberAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/>, those of a parameter that is a reference, marks
    /// it as an <c>in</c> or <c>ref readonly</c> one in C#.
    /// </summary>
    public static bool HasReadOnlyReference(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => HasReadOnly(reader, attributes) || Has(reader, attributes, CompilerServices, "RequiresLocationAttribute");

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a constructor that leaves <c>required</c>
    /// members to its caller, as every constructor of a type that has any does unless it is
    /// marked <c>[SetsRequiredMembers]</c>.
    /// </summary>
    public static bool LeavesRequiredMembers(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => RequiresFeature(reader, attributes, static feature => feature == RequiredMembers);

    /// <summary>
    /// Gets whether <paramref name="attributes"/> requires a compiler feature that this
    /// compiler does not know, through a <c>[CompilerFeatureRequired]</c> that is not optional.
    /// </summary>
    public static bool RequiresUnknownFeature(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => RequiresFeature(reader, attributes, static feature => feature is not ("RefStructs" or RequiredMembers));

    /// <summary>
    /// Gets whether <paramref name="attributes"/> marks a C# override that returns a more derived
    /// type than the method it overrides.
    /// </summary>
    public static bool HasPreserveBaseOverrides(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "PreserveBaseOverridesAttribute");

    /// <summary>
    /// Reads the name that a <c>[DefaultMember]</c> in <paramref name="attributes"/> gives the
    /// indexers of a type.
    /// </summary>
    /// <returns>The name, or <see langword="null"/> if there is no such attribute.</returns>
    public static string? ReadDefaultMember(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Find(reader, attributes, "System.Reflection", "DefaultMemberAttribute") is { } attribute
            ? ReadArguments(reader, attribute).ReadSerializedString()
            : null;

    /// <summary>
    /// Reads what the caller-info attribute in <paramref name="attributes"/>, those of a
    /// parameter, asks for, and the name in a <c>[CallerArgumentExpression]</c>. Of several, the
    /// first in this order counts, as in C#: line, file, function, argument. The file is not
    /// supported yet, so it counts as nothing.
    /// </summary>
    public static (CallerInfo Info, string? ArgumentName) ReadCallerInfo(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => Has(reader, attributes, CompilerServices, "CallerLineNumberAttribute") ? (CallerInfo.LineNumber, null)
            : Has(reader, attributes, CompilerServices, "CallerFilePathAttribute") ? (CallerInfo.None, null)
            : Has(reader, attributes, CompilerServices, "CallerMemberNameAttribute") ? (CallerInfo.MemberName, null)
            : Find(reader, attributes, CompilerServices, "CallerArgumentExpressionAttribute") is { } attribute
                ? (CallerInfo.ArgumentExpression, ReadArguments(reader, attribute).ReadSerializedString())
            : (CallerInfo.None, null);

    /// <summary>
    /// Reads the default value of a parameter of type <paramref name="type"/> that is not a
    /// constant in metadata but an attribute in <paramref name="attributes"/>: a <c>Decimal</c> or
    /// a <c>DateTime</c>.
    /// </summary>
    /// <returns>The arguments of the constructor of the type that creates the value, or none if there is no such attribute.</returns>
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

    /// <summary>
    /// Reads what <paramref name="attributes"/> tell a program that uses what they mark.
    /// </summary>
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
    /// Reads the <c>[Nullable]</c> among <paramref name="attributes"/>, which annotates a type
    /// and those in it, outermost first.
    /// </summary>
    /// <returns>One value for all of them, or one for each, or none if there is no such attribute.</returns>
    public static ImmutableArray<byte> ReadNullable(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => ReadNullable(reader, attributes, "NullableAttribute");

    /// <summary>
    /// Reads the <c>[NullableContext]</c> among <paramref name="attributes"/>, which is the
    /// annotation of everything inside what they mark that has none of its own.
    /// </summary>
    /// <returns>Its value, or <see langword="null"/> if there is none.</returns>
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

    /// <summary>
    /// Reads an <c>[Obsolete]</c>, whose constructors take nothing, a message, or a message and
    /// whether using what it marks is an error.
    /// </summary>
    private static UsageNotice ReadObsolete(MetadataReader reader, CustomAttribute attribute)
    {
        var parameterCount = CountParameters(reader, attribute);
        var value = ReadArguments(reader, attribute);
        var message = parameterCount > 0 ? value.ReadSerializedString() : null;
        var isError = parameterCount > 1 && value.ReadBoolean();
        return new UsageNotice(isError ? UsageNoticeKind.ObsoleteAsError : UsageNoticeKind.Obsolete, message);
    }

    /// <summary>
    /// Reads an <c>[Experimental]</c>, whose constructor takes the diagnostic id.
    /// </summary>
    private static UsageNotice ReadExperimental(MetadataReader reader, CustomAttribute attribute)
        => new(UsageNoticeKind.Experimental, ReadArguments(reader, attribute).ReadSerializedString());

    /// <summary>
    /// Gets a reader at the first argument of <paramref name="attribute"/>.
    /// </summary>
    private static BlobReader ReadArguments(MetadataReader reader, CustomAttribute attribute)
    {
        var value = reader.GetBlobReader(attribute.Value);
        _ = value.ReadUInt16(); // The prolog
        return value;
    }

    /// <summary>
    /// Gets how many parameters the constructor of <paramref name="attribute"/> has.
    /// </summary>
    private static int CountParameters(MetadataReader reader, CustomAttribute attribute)
        => ReadConstructorSignature(reader, attribute).ReadCompressedInteger();

    /// <summary>
    /// Gets a reader of the signature of the constructor of <paramref name="attribute"/>, after its header.
    /// </summary>
    private static BlobReader ReadConstructorSignature(MetadataReader reader, CustomAttribute attribute)
    {
        var signature = reader.GetBlobReader(attribute.Constructor.Kind == HandleKind.MethodDefinition
            ? reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).Signature
            : reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Signature);
        _ = signature.ReadSignatureHeader();
        return signature;
    }

    /// <summary>
    /// Gets whether <paramref name="attributes"/> has a <c>[CompilerFeatureRequired]</c>, not an
    /// optional one, for a feature that <paramref name="isFeature"/> accepts.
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

    /// <summary>
    /// Finds the first attribute of the type <paramref name="name"/> in <paramref name="namespace"/>.
    /// </summary>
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
