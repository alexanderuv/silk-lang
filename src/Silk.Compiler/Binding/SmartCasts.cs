using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What tests have proved, at one position in a function body, about the types of values that cannot change (section 7.3).
/// It belongs to the values, not to their names, so a variable that hides another starts without any.
/// </summary>
internal sealed class SmartCasts
{
    /// <summary>
    /// Where nothing has been tested.
    /// </summary>
    public static readonly SmartCasts None = new(ImmutableDictionary<StableValue, ImmutableArray<TypeSymbol>>.Empty, []);

    private readonly ImmutableDictionary<StableValue, ImmutableArray<TypeSymbol>> _types;

    private SmartCasts(ImmutableDictionary<StableValue, ImmutableArray<TypeSymbol>> types, ImmutableHashSet<string> unknownNames)
        => (_types, UnknownNames) = (types, unknownNames);

    /// <summary>
    /// Gets the values about which something is proved.
    /// </summary>
    public IEnumerable<StableValue> Values => _types.Keys;

    /// <summary>
    /// Gets the names of values that code may have tested which the parser skipped, so that their types are not known.
    /// </summary>
    public ImmutableHashSet<string> UnknownNames { get; }

    /// <summary>
    /// Gets the type that <paramref name="value"/> is declared with and those proved for it, in the order of the tests. It
    /// has all of them (rule 7.12.2). There are none if nothing is proved.
    /// </summary>
    public ImmutableArray<TypeSymbol> TypesOf(StableValue value) => _types.GetValueOrDefault(value, []);

    /// <summary>
    /// Returns these smart casts with <paramref name="types"/>, the declared type first, for <paramref name="value"/>. Nothing
    /// is proved for it if there are no others.
    /// </summary>
    public SmartCasts With(StableValue value, ImmutableArray<TypeSymbol> types)
        => new(types.Length > 1 ? _types.SetItem(value, types) : _types.Remove(value), UnknownNames);

    /// <summary>
    /// Returns these smart casts without what is proved for <paramref name="value"/>.
    /// </summary>
    public SmartCasts Without(StableValue value) => _types.ContainsKey(value) ? With(value, []) : this;

    /// <summary>
    /// Returns these smart casts with <paramref name="names"/> among the <see cref="UnknownNames"/>.
    /// </summary>
    public SmartCasts WithUnknown(IEnumerable<string> names)
        => UnknownNames.Union(names) is var all && all == UnknownNames ? this : new(_types, all);
}
