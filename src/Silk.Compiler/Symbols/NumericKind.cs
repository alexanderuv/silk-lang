namespace Silk.Compiler.Symbols;

/// <summary>
/// The numeric classification of a type, which drives operator resolution,
/// conversions, and the choice of signed, unsigned or floating-point IL.
/// </summary>
internal enum NumericKind
{
    /// <summary>Not a numeric type.</summary>
    None,

    /// <summary>A two's-complement signed integer.</summary>
    SignedInteger,

    /// <summary>An unsigned integer.</summary>
    UnsignedInteger,

    /// <summary>An IEEE 754 floating-point number.</summary>
    FloatingPoint,
}
