using System.Collections.Immutable;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A generic type with type arguments, such as <c>List&lt;Int&gt;</c>. Two of the same definition with equal type
/// arguments are equal.
/// </summary>
internal sealed class ConstructedTypeSymbol : TypeSymbol
{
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

    public NamedTypeSymbol Definition { get; }

    public ImmutableArray<TypeSymbol> TypeArguments { get; }

    public override string Name => $"{Definition.Name}<{string.Join(", ", TypeArguments)}>";

    public override bool IsValueType => Definition.IsValueType;

    public override bool Equals(TypeSymbol? other)
        => other is ConstructedTypeSymbol constructed
            && Definition == constructed.Definition
            && TypeArguments.SequenceEqual(constructed.TypeArguments);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Definition);
        foreach (var argument in TypeArguments)
            hash.Add(argument);
        return hash.ToHashCode();
    }
}
