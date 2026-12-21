using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Encodes the types that Silk code can name in the signatures of the emitted module.
/// </summary>
/// <remarks>
/// Primitive types are encoded by their primitive type code. Every other kind of type
/// will be encoded by a type handle; until the language binds them, encoding one
/// throws <see cref="NotSupportedException"/>. The signatures of .NET methods, which use
/// other types, are encoded by <see cref="MetadataReferences"/>. Types without a value (<c>Unit</c>,
/// <c>Nothing</c>) and the error type have no signature encoding:
/// <see cref="Encode"/> throws <see cref="ArgumentException"/> for them, and
/// <see cref="EncodeReturn"/> encodes a <c>Unit</c> return as <c>void</c>.
/// </remarks>
internal static class TypeMapper
{
    /// <summary>
    /// Encodes <paramref name="type"/> as a signature type (a parameter, local or field type).
    /// </summary>
    public static void Encode(SignatureTypeEncoder encoder, TypeSymbol type)
    {
        if (!type.HasValue)
            throw new ArgumentException($"Type '{type.Name}' cannot appear in a signature", nameof(type));

        if (type is not PrimitiveTypeSymbol primitive)
            throw new NotSupportedException($"Encoding type '{type.Name}' is not yet supported.");

        encoder.PrimitiveType(GetPrimitiveTypeCode(primitive.SpecialType));
    }

    /// <summary>
    /// Encodes <paramref name="type"/> as a method return type (<c>Unit</c> becomes <c>void</c>).
    /// </summary>
    public static void EncodeReturn(ReturnTypeEncoder encoder, TypeSymbol type)
    {
        if (!ReturnsValue(type))
            encoder.Void();
        else
            Encode(encoder.Type(), type);
    }

    /// <summary>
    /// Whether a method returning <paramref name="type"/> returns a value, rather than
    /// <c>void</c> (for <c>Unit</c>).
    /// </summary>
    public static bool ReturnsValue(TypeSymbol type) => type != TypeSymbol.Unit;

    private static PrimitiveTypeCode GetPrimitiveTypeCode(SpecialType specialType) => specialType switch
    {
        SpecialType.Int8 => PrimitiveTypeCode.SByte,
        SpecialType.Int16 => PrimitiveTypeCode.Int16,
        SpecialType.Int => PrimitiveTypeCode.Int32,
        SpecialType.Long => PrimitiveTypeCode.Int64,
        SpecialType.UInt8 => PrimitiveTypeCode.Byte,
        SpecialType.UInt16 => PrimitiveTypeCode.UInt16,
        SpecialType.UInt32 => PrimitiveTypeCode.UInt32,
        SpecialType.UInt64 => PrimitiveTypeCode.UInt64,
        SpecialType.Float => PrimitiveTypeCode.Single,
        SpecialType.Double => PrimitiveTypeCode.Double,
        SpecialType.Char => PrimitiveTypeCode.Char,
        SpecialType.String => PrimitiveTypeCode.String,
        SpecialType.Bool => PrimitiveTypeCode.Boolean,
        _ => throw new UnreachableException($"'{specialType}' has a value but no primitive type code."),
    };
}
