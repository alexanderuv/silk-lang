namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for symbols named in expressions: variables, parameters, functions and properties.
/// They live in a scope's value namespace, apart from types.
/// </summary>
internal abstract class ValueSymbol : Symbol
{
    /// <summary>
    /// Gets the type that declares the symbol, one of the program or of .NET, or <see langword="null"/> if it is no
    /// member of a type.
    /// </summary>
    public virtual NamedTypeSymbol? ContainingType => null;

}
