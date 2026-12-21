using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Turns the types in the signatures of <paramref name="assembly"/> into Silk types, or says
/// why no program can use them.
/// </summary>
internal sealed class SignatureTypeProvider(ReferenceSet references, ReferenceAssembly assembly)
    : ISignatureTypeProvider<SignatureType, object?>
{
    private readonly ReferenceSet _references = references;
    private readonly ReferenceAssembly _assembly = assembly;

    /// <inheritdoc/>
    public SignatureType GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
    {
        PrimitiveTypeCode.Void => new(TypeSymbol.Unit),
        PrimitiveTypeCode.Boolean => new(TypeSymbol.Bool),
        PrimitiveTypeCode.Char => new(TypeSymbol.Char),
        PrimitiveTypeCode.SByte => new(TypeSymbol.Int8),
        PrimitiveTypeCode.Byte => new(TypeSymbol.UInt8),
        PrimitiveTypeCode.Int16 => new(TypeSymbol.Int16),
        PrimitiveTypeCode.UInt16 => new(TypeSymbol.UInt16),
        PrimitiveTypeCode.Int32 => new(TypeSymbol.Int),
        PrimitiveTypeCode.UInt32 => new(TypeSymbol.UInt32),
        PrimitiveTypeCode.Int64 => new(TypeSymbol.Long),
        PrimitiveTypeCode.UInt64 => new(TypeSymbol.UInt64),
        PrimitiveTypeCode.Single => new(TypeSymbol.Float),
        PrimitiveTypeCode.Double => new(TypeSymbol.Double),
        PrimitiveTypeCode.String => new(TypeSymbol.String),
        PrimitiveTypeCode.Object when _references.FindType("System", "Object") is { } type => new(type),
        PrimitiveTypeCode.IntPtr or PrimitiveTypeCode.UIntPtr => SignatureType.Without(MemberObstacle.NativeIntegers),
        PrimitiveTypeCode.TypedReference => SignatureType.Without(MemberObstacle.RefStructs),
        _ => SignatureType.Without(MemberObstacle.UnknownFeature),
    };

    /// <inheritdoc/>
    public SignatureType GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        => FromSymbol(_references.GetSymbol(_assembly, handle));

    /// <inheritdoc/>
    public SignatureType GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        => _references.ResolveType(_assembly, reader, handle) is { } type
            ? FromSymbol(type)
            : SignatureType.Without(DescribeMissing(reader, handle));

    /// <inheritdoc/>
    public SignatureType GetSZArrayType(SignatureType elementType)
        => elementType.Obstacle is { } obstacle
            ? SignatureType.Without(obstacle) with { ElementType = elementType.Type }
            : new(new ArrayTypeSymbol(elementType.Type), ElementType: elementType.Type);

    /// <inheritdoc/>
    public SignatureType GetArrayType(SignatureType elementType, ArrayShape shape)
        => SignatureType.Without(MemberObstacle.Worst(elementType.Obstacle, MemberObstacle.MultidimensionalArray) ?? MemberObstacle.MultidimensionalArray);

    /// <inheritdoc/>
    public SignatureType GetByReferenceType(SignatureType elementType) => elementType with { IsByReference = true };

    /// <inheritdoc/>
    public SignatureType GetPointerType(SignatureType elementType) => SignatureType.Without(MemberObstacle.Pointer);

    /// <inheritdoc/>
    public SignatureType GetFunctionPointerType(MethodSignature<SignatureType> signature) => SignatureType.Without(MemberObstacle.FunctionPointer);

    /// <inheritdoc/>
    /// <remarks>
    /// A required modifier must be understood to use the member. An optional one may be ignored,
    /// but it is part of the signature a call refers to, so its type must be referenced. No
    /// compiler uses a constructed type as a modifier, so none is known.
    /// </remarks>
    public SignatureType GetModifiedType(SignatureType modifier, SignatureType unmodifiedType, bool isRequired)
    {
        var obstacle = modifier.Obstacle is { Kind: MemberObstacleKind.NeedsReference } missing ? missing
            : modifier.Type is MetadataTypeSymbol type && (!isRequired || IsKnownModifier(type)) ? null
            : MemberObstacle.UnknownFeature;
        return unmodifiedType with { Obstacle = MemberObstacle.Worst(unmodifiedType.Obstacle, obstacle) };
    }

    /// <inheritdoc/>
    public SignatureType GetGenericInstantiation(SignatureType genericType, ImmutableArray<SignatureType> typeArguments)
    {
        var obstacle = typeArguments.Aggregate(genericType.Obstacle, static (worst, argument) => MemberObstacle.Worst(worst, argument.Obstacle));
        var definition = genericType.Type as MetadataTypeSymbol;
        return new(
            definition is { Namespace: "System", MetadataName: "Nullable`1" } ? typeArguments[0].Type : SignatureType.Unrepresentable,
            obstacle,
            definition is { Namespace: "System", MetadataName: "ReadOnlySpan`1" } ? typeArguments[0].Type : null);
    }

    /// <inheritdoc/>
    public SignatureType GetGenericMethodParameter(object? genericContext, int index) => new(TypeSymbol.Error, MemberObstacle.GenericMethods);

    /// <inheritdoc/>
    public SignatureType GetGenericTypeParameter(object? genericContext, int index) => new(TypeSymbol.Error, MemberObstacle.GenericTypes);

    /// <inheritdoc/>
    public SignatureType GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    /// <inheritdoc/>
    public SignatureType GetPinnedType(SignatureType elementType) => elementType;

    private static SignatureType FromSymbol(MetadataTypeSymbol type) => new(type, type.Obstacle);

    /// <summary>
    /// Whether <paramref name="modifier"/> is a required modifier that changes nothing for a
    /// caller, or whose meaning the compiler knows.
    /// </summary>
    private static bool IsKnownModifier(MetadataTypeSymbol modifier) => (modifier.Namespace, modifier.MetadataName)
        is ("System.Runtime.InteropServices", "InAttribute")
        or ("System.Runtime.CompilerServices", "IsVolatile" or "IsExternalInit");

    /// <summary>
    /// Describes a type that the references do not have. A nested type is described by the
    /// type around it.
    /// </summary>
    private static MemberObstacle DescribeMissing(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        while (type.ResolutionScope.Kind == HandleKind.TypeReference)
            type = reader.GetTypeReference((TypeReferenceHandle)type.ResolutionScope);

        // A type of another module of the same assembly has no assembly of its own.
        if (type.ResolutionScope.Kind != HandleKind.AssemblyReference)
            return MemberObstacle.UnknownFeature;

        var (@namespace, name) = (reader.GetString(type.Namespace), reader.GetString(type.Name).Split('`')[0]);
        var assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
        return MemberObstacle.MissingReference(@namespace.Length == 0 ? name : $"{@namespace}.{name}", reader.GetString(assembly.Name));
    }
}
