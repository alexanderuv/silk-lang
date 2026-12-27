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
    private const string CompilerServices = "System.Runtime.CompilerServices";
    private const string ExternalInit = "IsExternalInit";
    private const string Volatile = "IsVolatile";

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
        PrimitiveTypeCode.Object => new(TypeSymbol.Any),
        PrimitiveTypeCode.IntPtr => new(TypeSymbol.NInt),
        PrimitiveTypeCode.UIntPtr => new(TypeSymbol.NUInt),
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
            : SignatureType.Without(_references.DescribeMissing(reader, handle));

    /// <inheritdoc/>
    public SignatureType GetSZArrayType(SignatureType elementType)
    {
        if (elementType.IsByReference || elementType.Type == TypeSymbol.Unit)
            throw new BadImageFormatException("An array has elements of a type that values can have.");

        return elementType.Obstacle is { } obstacle
            ? SignatureType.Without(obstacle) with { ElementType = elementType.Type }
            : new(new ArrayTypeSymbol(elementType.Type), ElementType: elementType.Type);
    }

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
    /// but it is part of the signature a call refers to, so its type must be referenced.
    /// </remarks>
    public SignatureType GetModifiedType(SignatureType modifier, SignatureType unmodifiedType, bool isRequired)
    {
        var obstacle = modifier.Obstacle is { Assembly: not null } missing ? missing
            : modifier.Type is MetadataTypeSymbol type && (!isRequired || IsKnownModifier(type)) ? null
            : MemberObstacle.UnknownFeature;
        var modified = unmodifiedType with { Obstacle = MemberObstacle.Worst(unmodifiedType.Obstacle, obstacle) };
        return isRequired && modifier.Type is MetadataTypeSymbol { Namespace: CompilerServices, MetadataName: var name }
            ? modified with { IsExternalInit = modified.IsExternalInit || name == ExternalInit, IsVolatile = modified.IsVolatile || name == Volatile }
            : modified;
    }

    /// <inheritdoc/>
    public SignatureType GetGenericInstantiation(SignatureType genericType, ImmutableArray<SignatureType> typeArguments)
    {
        var definition = genericType.Type as MetadataTypeSymbol;
        var isNullable = definition is { Namespace: "System", MetadataName: "Nullable`1" };
        var obstacle = typeArguments.Aggregate(isNullable ? null : genericType.Obstacle, static (worst, argument) => MemberObstacle.Worst(worst, argument.Obstacle));
        return new(
            !isNullable ? SignatureType.Unrepresentable
                // It stands for a type that Silk does not have, or does not know.
                : typeArguments[0].Type is var value && (value == TypeSymbol.Error || value == SignatureType.Unrepresentable) ? value
                : new NullableTypeSymbol(value),
            obstacle,
            definition is { Namespace: "System", MetadataName: "ReadOnlySpan`1" } ? typeArguments[0].Type : null);
    }

    /// <inheritdoc/>
    public SignatureType GetGenericMethodParameter(object? genericContext, int index) => new(TypeSymbol.Error, MemberObstacle.GenericMethods);

    /// <inheritdoc/>
    public SignatureType GetGenericTypeParameter(object? genericContext, int index) => new(TypeSymbol.Error, MemberObstacle.GenericTypes);

    /// <inheritdoc/>
    /// <remarks>Only a custom modifier can be a constructed type here, and none like that is known.</remarks>
    public SignatureType GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => SignatureType.Without(MemberObstacle.UnknownFeature);

    /// <inheritdoc/>
    public SignatureType GetPinnedType(SignatureType elementType) => throw new BadImageFormatException("Only a local is pinned.");

    private static SignatureType FromSymbol(MetadataTypeSymbol type) => new(type, type.Obstacle);

    /// <summary>
    /// Whether <paramref name="modifier"/> is a required modifier that changes nothing for a
    /// caller, or whose meaning the compiler knows.
    /// </summary>
    private static bool IsKnownModifier(MetadataTypeSymbol modifier) => (modifier.Namespace, modifier.MetadataName)
        is ("System.Runtime.InteropServices", "InAttribute")
        or (CompilerServices, Volatile or ExternalInit);
}
