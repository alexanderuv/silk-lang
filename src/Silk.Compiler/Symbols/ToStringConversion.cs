namespace Silk.Compiler.Symbols;

/// <summary>
/// How a value of a type is turned into text. Every place that converts a value
/// to a <c>String</c> (Print, string templates, <c>String + value</c>) uses this,
/// so they always agree.
/// </summary>
internal enum ToStringConversion
{
    /// <summary>The type has no value to convert (<c>Unit</c>, error type).</summary>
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
