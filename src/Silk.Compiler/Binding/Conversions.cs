using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The language's implicit conversions between built-in types, apart from those to <c>Any</c>,
/// which the binder adds to those to base classes and interfaces. Under
/// <em>explicit over implicit</em>, a value converts implicitly only when the
/// conversion is exact.
/// </summary>
internal static class Conversions
{
    /// <summary>
    /// Gets whether a value of type <paramref name="from"/> converts implicitly to
    /// <paramref name="to"/> (identity included). The non-identity conversions are
    /// exactly the widenings that represent every value of <paramref name="from"/>:
    /// <list type="bullet">
    /// <item><c>Nothing</c>, which has no values, to every type;</item>
    /// <item>an integer to a wider integer of the same signedness;</item>
    /// <item>an 8- or 16-bit integer to <c>Float</c> or <c>Double</c>, and a 32-bit integer to <c>Double</c>;</item>
    /// <item><c>Float</c> to <c>Double</c>;</item>
    /// <item><c>Char</c> to <c>Int</c> or <c>Long</c>;</item>
    /// <item>an array to one of the same type whose elements may be null, as an argument of a .NET member or a value assigned to one.</item>
    /// </list>
    /// Signed and unsigned integers never convert into each other implicitly.
    /// </summary>
    public static bool IsImplicit(TypeSymbol from, TypeSymbol to)
    {
        if (from == to || from == TypeSymbol.Nothing)
            return true;

        if (from is ArrayTypeSymbol array)
            return to is ArrayTypeSymbol target && target.Accepts(array);

        if (from == TypeSymbol.Char)
            return to.NumericKind == NumericKind.SignedInteger && to.BitWidth >= 32;

        if (from.IsInteger && to.IsInteger)
            return from.NumericKind == to.NumericKind && to.BitWidth > from.BitWidth;

        if (to.NumericKind == NumericKind.FloatingPoint)
        {
            // Float has a 24-bit significand and Double a 53-bit one.
            var significandBits = to.BitWidth == 32 ? 24 : 53;
            return from.IsInteger ? from.BitWidth < significandBits : from.NumericKind == NumericKind.FloatingPoint && to.BitWidth > from.BitWidth;
        }

        return false;
    }

    /// <summary>
    /// Gets the instruction that converts a number on the stack to integer type
    /// <paramref name="type"/>. It keeps the low bits of an integer.
    /// </summary>
    public static ILOpCode InstructionFor(TypeSymbol type) => (type.BitWidth, type.NumericKind) switch
    {
        (8, NumericKind.SignedInteger) => ILOpCode.Conv_i1,
        (8, NumericKind.UnsignedInteger) => ILOpCode.Conv_u1,
        (16, NumericKind.SignedInteger) => ILOpCode.Conv_i2,
        (16, NumericKind.UnsignedInteger) => ILOpCode.Conv_u2,
        (32, NumericKind.SignedInteger) => ILOpCode.Conv_i4,
        (32, NumericKind.UnsignedInteger) => ILOpCode.Conv_u4,
        (64, NumericKind.SignedInteger) => ILOpCode.Conv_i8,
        (64, NumericKind.UnsignedInteger) => ILOpCode.Conv_u8,
        _ => throw new ArgumentException($"'{type.Name}' is not an integer type.", nameof(type)),
    };

    /// <summary>
    /// Gets whether integer <paramref name="value"/> is represented exactly by
    /// floating-point type <paramref name="type"/>, conservatively: its magnitude is
    /// within the type's significand (2^24 for <c>Float</c>, 2^53 for <c>Double</c>).
    /// </summary>
    public static bool IsExactlyRepresentable(long value, TypeSymbol type)
    {
        var limit = 1L << (type.BitWidth == 32 ? 24 : 53);
        return value >= -limit && value <= limit;
    }

    /// <summary>
    /// Explains why numeric type <paramref name="from"/> does not convert implicitly to
    /// <paramref name="to"/>, for diagnostics.
    /// </summary>
    public static string WhyNotImplicit(TypeSymbol from, TypeSymbol to)
        => IsSignedUnsignedMix(from, to) && to.BitWidth >= from.BitWidth
            ? "signed and unsigned integers do not mix"
            : "the conversion could lose data";

    /// <summary>
    /// Explains why binary operands of numeric types <paramref name="left"/> and
    /// <paramref name="right"/> have no common type, for diagnostics.
    /// </summary>
    public static string WhyNoCommonType(TypeSymbol left, TypeSymbol right)
        => IsSignedUnsignedMix(left, right)
            ? "signed and unsigned integers do not mix"
            : "neither converts to the other without losing data";

    /// <summary>
    /// Gets whether one type is a signed integer and the other an unsigned integer.
    /// </summary>
    public static bool IsSignedUnsignedMix(TypeSymbol a, TypeSymbol b)
        => a.IsInteger && b.IsInteger && a.NumericKind != b.NumericKind;
}
