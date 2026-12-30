using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Encodes the primitive types in signatures. <see cref="MetadataReferences"/> encodes every other type, by a handle.
/// </summary>
internal static class TypeMapper
{
    public static void Encode(SignatureTypeEncoder encoder, TypeSymbol type)
    {
        if (!type.HasValue)
            throw new ArgumentException($"Type '{type.Name}' cannot appear in a signature", nameof(type));

        if (type is not PrimitiveTypeSymbol primitive)
            throw new NotSupportedException($"Encoding type '{type.Name}' needs a type handle.");

        encoder.PrimitiveType(GetPrimitiveTypeCode(primitive.SpecialType));
    }

    /// <summary>Whether a method that returns <paramref name="type"/> returns a value and is not <c>void</c>.</summary>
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
