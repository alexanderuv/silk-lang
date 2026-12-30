using Silk.Compiler.Text;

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

    /// <summary>Gets where the program names the type or member that it declares, or <see langword="null"/> for any other symbol.</summary>
    public virtual TextSpan? DeclaredAt => null;
}
