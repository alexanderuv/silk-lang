namespace Silk.Compiler.Symbols;

/// <summary>
/// The functions that the compiler itself implements: the lowerer replaces a call of each one.
/// </summary>
internal enum Intrinsic
{
    /// <summary>
    /// <c>Print(value)</c>, which writes the text of the value to the console. Its argument keeps
    /// its own type, so that no value is boxed to become text.
    /// </summary>
    Print,
}
