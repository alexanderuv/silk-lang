namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for all symbols in the symbol table.
/// </summary>
internal abstract class Symbol
{
    /// <summary>
    /// Gets the name of this symbol.
    /// </summary>
    public abstract string Name { get; }
}
