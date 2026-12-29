using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The types that a simple name refers to: one, or those of several imported namespaces or inherited interfaces, between
/// which the name is ambiguous.
/// </summary>
/// <param name="Name">The simple name.</param>
/// <param name="Level">The level the types were found at.</param>
/// <param name="Types">The types, at least one, in the order of the imports or interfaces.</param>
internal readonly record struct TypeLookup(string Name, LookupPosition Level, ImmutableArray<NamedType> Types)
{
    /// <summary>Gets whether the name can mean more than one type.</summary>
    public bool IsAmbiguous => Types.Length > 1;

    /// <summary>Gets whether the name is that of an import or a declaration that failed, or of an import that waits.</summary>
    public bool IsErroneous => Types[0].Type == TypeSymbol.Error;

    /// <summary>Gets whether the name is that of an import which can be bound only after a header that is pending.</summary>
    public bool IsWaiting { get; init; }
}
