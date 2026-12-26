namespace Silk.Compiler.Symbols;

/// <summary>
/// How a value of a type is turned into text. The lowerer converts every value that
/// becomes text (in Print, string templates and <c>String + value</c>) by this, so
/// they always agree.
/// </summary>
internal enum ToStringConversion
{
    /// <summary>The type has no value to convert (<c>Unit</c>, <c>Nothing</c>, error type).</summary>
    None,

    /// <summary>The value already is a string, or null, whose text is <c>null</c>.</summary>
    Identity,

    /// <summary>Booleans format as the Silk keywords <c>true</c> and <c>false</c>.</summary>
    BoolKeyword,

    /// <summary>
    /// <c>System.Convert.ToString(value, CultureInfo.InvariantCulture)</c>, so output
    /// does not depend on the machine's locale.
    /// </summary>
    InvariantCulture,

    /// <summary>
    /// The text of the 64-bit integer that an <c>NInt</c> or <c>NUInt</c> converts to exactly,
    /// because <c>System.Convert</c> has no overload for them.
    /// </summary>
    NativeInteger,

    /// <summary>
    /// The text that a method of the value gives, <c>IFormattable.ToString(null, CultureInfo.InvariantCulture)</c>
    /// or else <c>ToString()</c>, for <c>Any</c>, every .NET type and every type that the program
    /// declares. The value of a reference type may also be null or a boxed <c>Bool</c>, which have
    /// texts of their own.
    /// </summary>
    OwnMethod,
}
