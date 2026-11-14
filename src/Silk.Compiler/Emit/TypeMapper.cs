using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Encodes Silk types as metadata signatures by reading the
/// primitive type model on <see cref="TypeSymbol"/>.
/// </summary>
/// <remarks>
/// Error-typed symbols must never reach emission (binding errors stop the
/// pipeline first), so every encoding throws for them.
/// </remarks>
internal static class TypeMapper
{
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
}
