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

    /// <summary>The value already is a string.</summary>
    Identity,

    /// <summary>Booleans format as the Silk keywords <c>true</c> and <c>false</c>.</summary>
    BoolKeyword,

    /// <summary>
    /// <c>System.Convert.ToString(value, CultureInfo.InvariantCulture)</c>, so output
    /// does not depend on the machine's locale.
    /// </summary>
    InvariantCulture,
}
