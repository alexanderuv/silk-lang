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
    /// Gets the name of the symbol in Silk, which for a constructor or an indexer is the keyword that declares one.
    /// </summary>
    public virtual string MemberName => Name;

    /// <summary>
    /// Gets the name of a member that its type declares to implement one of an interface explicitly, or
    /// <see langword="null"/> for any other symbol.
    /// </summary>
    public virtual ExplicitName? ExplicitName => null;

    /// <summary>
    /// Gets the name of the symbol, without the interface before it if it has an <see cref="ExplicitName"/>.
    /// </summary>
    public string SimpleName => ExplicitName?.Member ?? Name;

    /// <summary>
    /// Gets why a program cannot use the symbol, or <see langword="null"/> if it can.
    /// </summary>
    public virtual MemberObstacle? Obstacle => null;

    /// <summary>
    /// Gets why no member of the program can override or implement this one, or <see langword="null"/> if one can as far as the
    /// kind and the signature of the member are concerned.
    /// </summary>
    /// <remarks>
    /// Only a method or property is asked for it. Whether .NET lets a subclass override that one at all is another question
    /// (see <see cref="FunctionSymbol.CanBeOverridden"/>).
    /// </remarks>
    public virtual string? DeclarationObstacle => null;
}
