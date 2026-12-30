namespace Silk.Compiler.Symbols;

/// <summary>
/// How a value of a type is turned into text, always the same in <c>Print</c>, string templates and
/// <c>String + value</c>.
/// </summary>
internal enum ToStringConversion
{
    /// <summary>The type has no value to convert.</summary>
    None,

    /// <summary>The value already is a string, or null, whose text is <c>null</c>.</summary>
    Identity,

    /// <summary>Booleans format as the Silk keywords <c>true</c> and <c>false</c>.</summary>
    BoolKeyword,

    /// <summary><c>System.Convert.ToString(value, CultureInfo.InvariantCulture)</c>.</summary>
    InvariantCulture,

    /// <summary>
    /// The text of an <c>NInt</c> or <c>NUInt</c> as a 64-bit integer, because <c>System.Convert</c> has no overload
    /// for them.
    /// </summary>
    NativeInteger,

    /// <summary>
    /// <c>IFormattable.ToString(null, CultureInfo.InvariantCulture)</c>, or else <c>ToString()</c>. A null reference or
    /// a boxed <c>Bool</c> has a text of its own.
    /// </summary>
    OwnMethod,
}
