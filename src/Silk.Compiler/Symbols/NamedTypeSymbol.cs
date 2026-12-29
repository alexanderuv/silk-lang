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
/// different types, so each declaration must have exactly one symbol. A type from metadata is a
/// <see cref="References.MetadataTypeSymbol"/>, and one that the program declares a
/// <see cref="DeclaredTypeSymbol"/>.
/// </remarks>
internal class NamedTypeSymbol : TypeSymbol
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
    public sealed override string Name { get; }

    /// <summary>
    /// Gets the name of the type with its namespace, as a program writes it.
    /// </summary>
    public virtual string FullName => Namespace.Length == 0 ? Name : $"{Namespace}.{Name}";

    /// <summary>
    /// Gets the number of type parameters (0 for a non-generic type).
    /// </summary>
    public int Arity { get; }

    /// <summary>
    /// Gets the type that values of this one have in Silk, such as <c>Int</c> for the .NET type <c>System.Int32</c>: the
    /// primitive type that it represents, or else the type itself.
    /// </summary>
    public virtual TypeSymbol SilkType => this;

    /// <summary>
    /// Gets every interface that the values of the type also have and whose members they inherit, each once.
    /// </summary>
    public virtual IEnumerable<NamedTypeSymbol> AllInterfaces => [];

    /// <inheritdoc/>
    public sealed override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public sealed override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
