using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What tests have proved, at one position in a function body, about the types of variables that cannot change (section 7.3).
/// It belongs to the variables, not to their names, so one that hides another starts without any.
/// </summary>
internal sealed class SmartCasts
{
    /// <summary>
    /// Where nothing has been tested.
    /// </summary>
    public static readonly SmartCasts None = new(ImmutableDictionary<ValueSymbol, ImmutableArray<TypeSymbol>>.Empty, []);

    private readonly ImmutableDictionary<ValueSymbol, ImmutableArray<TypeSymbol>> _types;

    private SmartCasts(ImmutableDictionary<ValueSymbol, ImmutableArray<TypeSymbol>> types, ImmutableHashSet<string> unknownNames)
        => (_types, UnknownNames) = (types, unknownNames);

    /// <summary>
    /// Gets the variables about which something is proved.
    /// </summary>
    public IEnumerable<ValueSymbol> Variables => _types.Keys;

    /// <summary>
    /// Gets the names of variables that code may have tested which the parser skipped, so that their types are not known.
    /// </summary>
    public ImmutableHashSet<string> UnknownNames { get; }

    /// <summary>
    /// Gets the type that <paramref name="variable"/> is declared with and those proved for it, in the order of the tests. Its
    /// value has all of them (rule 7.12.2). There are none if nothing is proved.
    /// </summary>
    public ImmutableArray<TypeSymbol> TypesOf(ValueSymbol variable) => _types.GetValueOrDefault(variable, []);

    /// <summary>
    /// Returns these smart casts with <paramref name="types"/>, the declared type first, for <paramref name="variable"/>. Nothing
    /// is proved for it if there are no others.
    /// </summary>
    public SmartCasts With(ValueSymbol variable, ImmutableArray<TypeSymbol> types)
        => new(types.Length > 1 ? _types.SetItem(variable, types) : _types.Remove(variable), UnknownNames);

    /// <summary>
    /// Returns these smart casts with <paramref name="names"/> among the <see cref="UnknownNames"/>.
    /// </summary>
    public SmartCasts WithUnknown(IEnumerable<string> names)
        => UnknownNames.Union(names) is var all && all == UnknownNames ? this : new(_types, all);
}
