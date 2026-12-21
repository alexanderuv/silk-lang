using System.Collections.Immutable;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A generic type definition applied to type arguments, such as <c>List&lt;Int&gt;</c>.
/// </summary>
/// <remarks>
/// Constructed types are equal when their definitions are the same type and their
/// type arguments are equal in order, so two separately constructed
/// <c>List&lt;Int&gt;</c> are the same type.
/// </remarks>
internal sealed class ConstructedTypeSymbol : TypeSymbol
{
    /// <summary>
    /// Creates <paramref name="definition"/> applied to <paramref name="typeArguments"/>,
    /// one per type parameter.
    /// </summary>
    public ConstructedTypeSymbol(NamedTypeSymbol definition, ImmutableArray<TypeSymbol> typeArguments)
    {
        if (definition.Arity == 0)
            throw new ArgumentException($"'{definition.Name}' is not generic.", nameof(definition));

        if (typeArguments.IsDefault)
            throw new ArgumentException("The type arguments are missing.", nameof(typeArguments));

        if (typeArguments.Length != definition.Arity)
        {
            throw new ArgumentException(
                $"'{definition.Name}' takes {definition.Arity} type arguments, not {typeArguments.Length}.",
                nameof(typeArguments));
        }

        Definition = definition;
        TypeArguments = typeArguments;
    }

    /// <summary>
    /// Gets the generic type definition.
    /// </summary>
    public NamedTypeSymbol Definition { get; }

    /// <summary>
    /// Gets the type arguments, in the order of the definition's type parameters.
    /// </summary>
    public ImmutableArray<TypeSymbol> TypeArguments { get; }

    /// <inheritdoc/>
    public override string Name => $"{Definition.Name}<{string.Join(", ", TypeArguments)}>";

    /// <inheritdoc/>
    public override bool IsValueType => Definition.IsValueType;

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is ConstructedTypeSymbol constructed
            && Definition == constructed.Definition
            && TypeArguments.SequenceEqual(constructed.TypeArguments);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Definition);
        foreach (var argument in TypeArguments)
            hash.Add(argument);
        return hash.ToHashCode();
    }
}
