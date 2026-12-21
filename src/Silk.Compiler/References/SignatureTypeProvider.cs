using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Turns the types in the signatures of <paramref name="assembly"/> into Silk types.
/// </summary>
/// <remarks>
/// A type that Silk cannot represent yet is <see langword="null"/>, and so is a type made from
/// one: generic types and type parameters, nested types, native-sized integers, arrays with
/// more than one dimension, by-reference types, pointers, and types with a required modifier.
/// So is a type from an assembly that is not referenced.
/// </remarks>
internal sealed class SignatureTypeProvider(ReferenceSet references, ReferenceAssembly assembly)
    : ISignatureTypeProvider<TypeSymbol?, object?>
{
    private readonly ReferenceSet _references = references;
    private readonly ReferenceAssembly _assembly = assembly;

    /// <inheritdoc/>
    public TypeSymbol? GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
    {
        PrimitiveTypeCode.Void => TypeSymbol.Unit,
        PrimitiveTypeCode.Boolean => TypeSymbol.Bool,
        PrimitiveTypeCode.Char => TypeSymbol.Char,
        PrimitiveTypeCode.SByte => TypeSymbol.Int8,
        PrimitiveTypeCode.Byte => TypeSymbol.UInt8,
        PrimitiveTypeCode.Int16 => TypeSymbol.Int16,
        PrimitiveTypeCode.UInt16 => TypeSymbol.UInt16,
        PrimitiveTypeCode.Int32 => TypeSymbol.Int,
        PrimitiveTypeCode.UInt32 => TypeSymbol.UInt32,
        PrimitiveTypeCode.Int64 => TypeSymbol.Long,
        PrimitiveTypeCode.UInt64 => TypeSymbol.UInt64,
        PrimitiveTypeCode.Single => TypeSymbol.Float,
        PrimitiveTypeCode.Double => TypeSymbol.Double,
        PrimitiveTypeCode.String => TypeSymbol.String,
        PrimitiveTypeCode.Object => _references.FindType("System", "Object"),
        _ => null,
    };

    /// <inheritdoc/>
    public TypeSymbol? GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        => reader.GetTypeDefinition(handle).IsNested ? null : _references.GetSymbol(_assembly, handle);

    /// <inheritdoc/>
    public TypeSymbol? GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeReference(handle);
        if (type.ResolutionScope.Kind != HandleKind.AssemblyReference)
            return null;

        var scope = reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
        return _references.FindType(reader.GetString(scope.Name), reader.GetString(type.Namespace), reader.GetString(type.Name));
    }

    /// <inheritdoc/>
    public TypeSymbol? GetSZArrayType(TypeSymbol? elementType) => elementType is null ? null : new ArrayTypeSymbol(elementType);

    /// <inheritdoc/>
    public TypeSymbol? GetModifiedType(TypeSymbol? modifier, TypeSymbol? unmodifiedType, bool isRequired)
        => isRequired ? null : unmodifiedType;

    /// <inheritdoc/>
    public TypeSymbol? GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetGenericInstantiation(TypeSymbol? genericType, ImmutableArray<TypeSymbol?> typeArguments) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetGenericMethodParameter(object? genericContext, int index) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetGenericTypeParameter(object? genericContext, int index) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetArrayType(TypeSymbol? elementType, ArrayShape shape) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetByReferenceType(TypeSymbol? elementType) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetPointerType(TypeSymbol? elementType) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetFunctionPointerType(MethodSignature<TypeSymbol?> signature) => null;

    /// <inheritdoc/>
    public TypeSymbol? GetPinnedType(TypeSymbol? elementType) => null;
}
