using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Reads the constants of metadata: the values of C# <c>const</c> fields and the default values of parameters.
/// </summary>
internal static class MetadataConstant
{
    /// <summary>
    /// Reads the constant <paramref name="handle"/>, whatever its type is.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> if it is <c>null</c>.</returns>
    public static ConstantValue? Read(MetadataReader reader, ConstantHandle handle)
    {
        var constant = reader.GetConstant(handle);
        return reader.GetBlobReader(constant.Value).ReadConstant(constant.TypeCode) is { } value ? ConstantValue.CreateFromBoxed(value) : null;
    }

    /// <summary>
    /// Reads the constant <paramref name="handle"/> of a field of type <paramref name="type"/>.
    /// </summary>
    /// <returns>
    /// The value, of the underlying type if <paramref name="type"/> is an enum and of <c>Int</c>
    /// or <c>UInt32</c> if it is <c>NInt</c> or <c>NUInt</c>, or <see langword="null"/> if it is <c>null</c>.
    /// </returns>
    /// <exception cref="BadImageFormatException">The value is of another type.</exception>
    public static ConstantValue? Read(MetadataReader reader, ConstantHandle handle, TypeSymbol type)
    {
        if (Read(reader, handle) is not { } value)
            return null;

        var isOfType = type switch
        {
            // C# has constants of these types, in as many bits as every platform has.
            PrimitiveTypeSymbol { SpecialType: SpecialType.NInt } => value.Type == SpecialType.Int,
            PrimitiveTypeSymbol { SpecialType: SpecialType.NUInt } => value.Type == SpecialType.UInt32,
            PrimitiveTypeSymbol { SpecialType: SpecialType.Any } => true,
            PrimitiveTypeSymbol primitive => primitive.SpecialType == value.Type,
            MetadataTypeSymbol { Kind: MetadataTypeKind.Enum } => value.Type != SpecialType.String,
            _ => false,
        };
        return isOfType ? value : throw new BadImageFormatException("A constant has a value of its own type.");
    }
}
