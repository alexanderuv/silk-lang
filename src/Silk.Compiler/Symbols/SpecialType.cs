namespace Silk.Compiler.Symbols;

/// <summary>
/// Identifies a primitive type: one built into the language rather than declared.
/// </summary>
internal enum SpecialType
{
    /// <summary>The root type <c>Any</c>, which every value converts to.</summary>
    Any,

    /// <summary>The 8-bit signed integer type <c>Int8</c>.</summary>
    Int8,

    /// <summary>The 16-bit signed integer type <c>Int16</c>.</summary>
    Int16,

    /// <summary>The 32-bit signed integer type <c>Int</c>.</summary>
    Int,

    /// <summary>The 64-bit signed integer type <c>Long</c>.</summary>
    Long,

    /// <summary>The 8-bit unsigned integer type <c>UInt8</c>.</summary>
    UInt8,

    /// <summary>The 16-bit unsigned integer type <c>UInt16</c>.</summary>
    UInt16,

    /// <summary>The 32-bit unsigned integer type <c>UInt32</c>.</summary>
    UInt32,

    /// <summary>The 64-bit unsigned integer type <c>UInt64</c>.</summary>
    UInt64,

    /// <summary>The signed integer type <c>NInt</c>, as wide as a pointer.</summary>
    NInt,

    /// <summary>The unsigned integer type <c>NUInt</c>, as wide as a pointer.</summary>
    NUInt,

    /// <summary>The 32-bit floating-point type <c>Float</c>.</summary>
    Float,

    /// <summary>The 64-bit floating-point type <c>Double</c>.</summary>
    Double,

    /// <summary>The UTF-16 code unit type <c>Char</c>.</summary>
    Char,

    /// <summary>The string type <c>String</c>.</summary>
    String,

    /// <summary>The boolean type <c>Bool</c>.</summary>
    Bool,

    /// <summary>The unit type <c>Unit</c>, which has no value.</summary>
    Unit,

    /// <summary>The bottom type <c>Nothing</c>, which has no values.</summary>
    Nothing,
}
