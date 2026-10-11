using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The language's implicit conversions between built-in types. Under
/// <em>explicit over implicit</em>, a value converts implicitly only when the
/// conversion is exact.
/// </summary>
public static class Conversions
{
    /// <summary>
    /// Gets whether a value of type <paramref name="from"/> converts implicitly to
    /// <paramref name="to"/> (identity included).
    /// </summary>
    public static bool IsImplicit(TypeSymbol from, TypeSymbol to) => from == to;

    /// <summary>
    /// Explains why numeric type <paramref name="from"/> does not convert implicitly to
    /// <paramref name="to"/>, for diagnostics.
    /// </summary>
    public static string WhyNotImplicit(TypeSymbol from, TypeSymbol to)
        => IsSignedUnsignedMix(from, to) && to.BitWidth >= from.BitWidth
            ? "signed and unsigned integers do not mix"
            : "the conversion could lose data";

    /// <summary>
    /// Gets whether one type is a signed integer and the other an unsigned integer.
    /// </summary>
    public static bool IsSignedUnsignedMix(TypeSymbol a, TypeSymbol b)
        => a.IsInteger && b.IsInteger && a.NumericKind != b.NumericKind;
}
