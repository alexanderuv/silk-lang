using System.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// What an import of a type makes available under one name: the types with that full name,
/// for every number of type parameters it is declared with.
/// </summary>
/// <param name="Type">The type without type parameters, if there is one.</param>
/// <param name="Generic">The generic type with the fewest type parameters, if there is one.</param>
internal sealed record ImportedType(NamedType? Type, NamedType? Generic)
{
    /// <summary>Gets one of the types: they have the same full name.</summary>
    public NamedType Any => Type ?? Generic ?? throw new UnreachableException("An import has a type.");

    public static ImportedType? From(NamedType? type, NamedType? generic) => type is null && generic is null ? null : new(type, generic);
}
