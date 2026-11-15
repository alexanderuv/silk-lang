using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Maps the type model onto metadata: it encodes Silk types in signatures and names
/// the .NET types that represent them.
/// </summary>
/// <remarks>
/// Primitive types are encoded by their primitive type code. Every other kind of type
/// will be encoded by a type handle; until the language binds them, encoding one
/// throws <see cref="NotSupportedException"/>. Types without a value (<c>Unit</c>,
/// <c>Nothing</c>) and error types are never a parameter, local or field type (a
/// <c>Unit</c> return is encoded as <c>void</c> by <see cref="EncodeReturn"/>, and
/// binding errors stop the pipeline before an error type reaches emission), so
/// <see cref="Encode"/> throws <see cref="ArgumentException"/> for them.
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

    /// <summary>
    /// Gets the namespace and metadata name of the <c>System</c> type that represents
    /// the primitive <paramref name="type"/>, e.g. <c>System</c> and <c>String</c> for <c>String</c>.
    /// </summary>
    public static (string Namespace, string Name) GetMetadataName(TypeSymbol type)
    {
        if (!type.HasValue)
            throw new ArgumentException($"Type '{type.Name}' is not represented by a .NET type.", nameof(type));

        if (type is not PrimitiveTypeSymbol primitive)
            throw new NotSupportedException($"Naming type '{type.Name}' is not yet supported.");

        return ("System", primitive.SpecialType switch
        {
            SpecialType.Int8 => "SByte",
            SpecialType.Int16 => "Int16",
            SpecialType.Int => "Int32",
            SpecialType.Long => "Int64",
            SpecialType.UInt8 => "Byte",
            SpecialType.UInt16 => "UInt16",
            SpecialType.UInt32 => "UInt32",
            SpecialType.UInt64 => "UInt64",
            SpecialType.Float => "Single",
            SpecialType.Double => "Double",
            SpecialType.Char => "Char",
            SpecialType.String => "String",
            SpecialType.Bool => "Boolean",
            var specialType => throw new UnreachableException($"'{specialType}' has a value but no .NET type."),
        });
    }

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
