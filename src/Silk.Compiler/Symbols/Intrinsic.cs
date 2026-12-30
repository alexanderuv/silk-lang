namespace Silk.Compiler.Symbols;

/// <summary>The functions that the compiler itself implements: the lowerer replaces each call.</summary>
internal enum Intrinsic
{
    /// <summary>
    /// <c>Print(value)</c>. Its argument is not converted to the type of its parameter, <c>Any</c>, so that a number is
    /// not boxed to become text.
    /// </summary>
    Print,

    /// <summary>A member such as <c>ToInt()</c>, which converts the number it is called on.</summary>
    NumericConversion,
}
