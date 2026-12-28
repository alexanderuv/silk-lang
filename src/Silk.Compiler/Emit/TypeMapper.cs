using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Encodes the primitive types in the signatures of the emitted module.
/// <see cref="MetadataReferences"/> encodes every other type, by a handle.
/// </summary>
/// <remarks>
/// Types without a value (<c>Unit</c>, <c>Nothing</c>) and the error type have no signature
/// encoding, so <see cref="Encode"/> throws <see cref="ArgumentException"/> for them. A
/// <c>Unit</c> or <c>Nothing</c> return is encoded as <c>void</c> (see <see cref="ReturnsValue"/>).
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
            throw new NotSupportedException($"Encoding type '{type.Name}' needs a type handle.");

        encoder.PrimitiveType(GetPrimitiveTypeCode(primitive.SpecialType));
    }

    /// <summary>
    /// Whether a method returning <paramref name="type"/> returns a value, rather than
    /// <c>void</c> (for <c>Unit</c> and <c>Nothing</c>).
    /// </summary>
    public static bool ReturnsValue(TypeSymbol type) => type.DotNetType != TypeSymbol.Unit;

    private static PrimitiveTypeCode GetPrimitiveTypeCode(SpecialType specialType) => specialType switch
    {
        SpecialType.Any => PrimitiveTypeCode.Object,
        SpecialType.Int8 => PrimitiveTypeCode.SByte,
        SpecialType.Int16 => PrimitiveTypeCode.Int16,
        SpecialType.Int => PrimitiveTypeCode.Int32,
        SpecialType.Long => PrimitiveTypeCode.Int64,
        SpecialType.UInt8 => PrimitiveTypeCode.Byte,
        SpecialType.UInt16 => PrimitiveTypeCode.UInt16,
        SpecialType.UInt32 => PrimitiveTypeCode.UInt32,
        SpecialType.UInt64 => PrimitiveTypeCode.UInt64,
        SpecialType.NInt => PrimitiveTypeCode.IntPtr,
        SpecialType.NUInt => PrimitiveTypeCode.UIntPtr,
        SpecialType.Float => PrimitiveTypeCode.Single,
        SpecialType.Double => PrimitiveTypeCode.Double,
        SpecialType.Char => PrimitiveTypeCode.Char,
        SpecialType.String => PrimitiveTypeCode.String,
        SpecialType.Bool => PrimitiveTypeCode.Boolean,
        _ => throw new UnreachableException($"'{specialType}' has a value but no primitive type code."),
    };
}
