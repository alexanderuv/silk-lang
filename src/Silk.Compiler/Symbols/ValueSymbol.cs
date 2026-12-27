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

    /// <summary>
    /// Gets whether the type of the values is a platform type <c>T!</c>: they come from a .NET member that says nothing
    /// about null, or the type is inferred from such a value or taken over from such a member (rule 7.16).
    /// </summary>
    public virtual bool HasPlatformType => false;
}
