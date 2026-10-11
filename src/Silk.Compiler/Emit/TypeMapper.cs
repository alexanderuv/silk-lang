using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Maps Silk types to .NET types and metadata signatures by reading the
/// primitive type model on <see cref="TypeSymbol"/>.
/// </summary>
/// <remarks>
/// Error-typed symbols must never reach emission (binding errors stop the
/// pipeline first), so every mapping throws for them.
/// </remarks>
public static class TypeMapper
{
    /// <summary>
    /// Gets the .NET type corresponding to a Silk type.
    /// </summary>
    public static Type GetClrType(TypeSymbol type)
        => type.ClrType ?? throw new ArgumentException($"Unknown type: {type.Name}", nameof(type));

    /// <summary>
    /// Gets the type name string used in metadata for a Silk type.
    /// </summary>
    public static string GetTypeName(TypeSymbol type)
        => GetClrType(type).FullName!;

    /// <summary>
    /// Encodes <paramref name="type"/> as a signature type (a parameter, local or field type).
    /// </summary>
    public static void Encode(SignatureTypeEncoder encoder, TypeSymbol type)
    {
        var code = type.SignatureCode
            ?? throw new ArgumentException($"Type '{type.Name}' cannot appear in a signature", nameof(type));
        encoder.PrimitiveType(code);
    }

    /// <summary>
    /// Encodes <paramref name="type"/> as a method return type (<c>Unit</c> becomes <c>void</c>).
    /// </summary>
    public static void EncodeReturn(ReturnTypeEncoder encoder, TypeSymbol type)
    {
        if (type == TypeSymbol.Unit)
            encoder.Void();
        else
            Encode(encoder.Type(), type);
    }
}
