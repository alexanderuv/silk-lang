namespace Silk.Compiler.Symbols;

/// <summary>
/// The functions that the compiler itself implements: the lowerer replaces a call of each one.
/// </summary>
internal enum Intrinsic
{
    /// <summary>
    /// <c>Print(value)</c>, which writes the text of the value to the console. Its
    /// argument is not converted to the type of its parameter, <c>Any</c>, so that a number is not
    /// boxed to become text.
    /// </summary>
    Print,

    /// <summary>
    /// A member such as <c>ToInt()</c>, which converts the number it is called on (see
    /// <see cref="Symbols.NumericConversion"/>).
    /// </summary>
    NumericConversion,
}
