using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The names that one message gives to types: their simple names, or, where different types of the
/// message have the same one, their full names.
/// </summary>
internal sealed class TypeNames
{
    // The simple names that different types have.
    private readonly ImmutableHashSet<string> _shared;

    /// <summary>
    /// Creates the names for a message about <paramref name="types"/>.
    /// </summary>
    public TypeNames(IEnumerable<TypeSymbol> types)
        => _shared = [.. types.Select(WithoutArrays).Distinct().GroupBy(static type => type.Name).Where(static named => named.Skip(1).Any()).Select(static named => named.Key)];

    /// <summary>
    /// Names the two types of a message.
    /// </summary>
    public static (string First, string Second) Of(TypeSymbol first, TypeSymbol second)
    {
        var names = new TypeNames([first, second]);
        return (names.Of(first), names.Of(second));
    }

    /// <summary>
    /// Gets the name of <paramref name="type"/>, one of the types of the message.
    /// </summary>
    public string Of(TypeSymbol type) => type switch
    {
        ArrayTypeSymbol array => array.NameOf(Of(array.ElementType)),
        NullableTypeSymbol nullable => nullable.NameOf(Of(nullable.UnderlyingType)),
        _ when !_shared.Contains(type.Name) => type.Name,
        _ => FullNameOf(type),
    };

    /// <summary>
    /// Gets the name of <paramref name="type"/> with its namespace and the types around it.
    /// </summary>
    public static string FullNameOf(TypeSymbol type) => type switch
    {
        ArrayTypeSymbol array => array.NameOf(FullNameOf(array.ElementType)),
        NullableTypeSymbol nullable => nullable.NameOf(FullNameOf(nullable.UnderlyingType)),
        NamedTypeSymbol named => named.FullName,
        // It has no value, but .NET has a name for it, which a program can write.
        _ when type == TypeSymbol.Unit => "System.Void",
        PrimitiveTypeSymbol { HasValue: true } primitive when CoreTypes.GetMetadataName(primitive) is var (@namespace, name) => $"{@namespace}.{name}",
        _ => type.Name,
    };

    private static TypeSymbol WithoutArrays(TypeSymbol type) => type.NonNullable is ArrayTypeSymbol array ? WithoutArrays(array.ElementType) : type.NonNullable;
}
