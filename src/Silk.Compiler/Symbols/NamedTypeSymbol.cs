using System.Runtime.CompilerServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type declared by name, in Silk source or in a referenced assembly's metadata,
/// such as a class or struct. A generic one is a definition with
/// <see cref="Arity"/> type parameters, which a <see cref="ConstructedTypeSymbol"/>
/// applies to type arguments.
/// </summary>
/// <remarks>
/// A named type is equal only to itself: two declarations with the same name are
/// different types, so each declaration must have exactly one symbol.
/// </remarks>
internal sealed class NamedTypeSymbol : TypeSymbol
{
    /// <summary>
    /// Creates the symbol of the type <paramref name="name"/> declared in
    /// <paramref name="namespace"/> with <paramref name="arity"/> type parameters.
    /// </summary>
    public NamedTypeSymbol(string @namespace, string name, int arity = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(arity);
        Namespace = @namespace;
        Name = name;
        Arity = arity;
    }

    /// <summary>
    /// Gets the namespace the type is declared in, or an empty string for the global namespace.
    /// </summary>
    public string Namespace { get; }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the number of type parameters (0 for a non-generic type).
    /// </summary>
    public int Arity { get; }

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
