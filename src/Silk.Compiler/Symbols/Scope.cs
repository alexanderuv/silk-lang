using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for scopes in the symbol table. A scope maps each name to the set of
/// symbols declared under it (its candidates), so that one name can carry several
/// declarations, such as function overloads.
/// </summary>
internal abstract class Scope(Scope? parent = null)
{
    private readonly Dictionary<string, ImmutableArray<Symbol>> _symbols = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the parent scope, or null if this is the global scope.
    /// </summary>
    public Scope? Parent { get; } = parent;

    /// <summary>
    /// Gets every symbol declared under <paramref name="name"/> in the innermost scope,
    /// starting from this one and moving outward, that declares it, in declaration order.
    /// Returns an empty array when no scope declares the name.
    /// </summary>
    public ImmutableArray<Symbol> LookupCandidates(string name)
    {
        for (var scope = this; scope is not null; scope = scope.Parent)
        {
            if (scope._symbols.TryGetValue(name, out var candidates))
                return candidates;
        }

        return [];
    }

    /// <summary>
    /// Gets every symbol declared under <paramref name="name"/> in this scope only (not
    /// parent scopes), in declaration order. Returns an empty array when there is none.
    /// </summary>
    public ImmutableArray<Symbol> LookupLocalCandidates(string name)
        => _symbols.GetValueOrDefault(name, []);

    /// <summary>
    /// Attempts to look up a symbol by name in this scope or parent scopes. When the
    /// innermost scope that declares the name holds several candidates, returns the first
    /// declared; use <see cref="LookupCandidates"/> to get all of them.
    /// </summary>
    public bool TryLookup(string name, [NotNullWhen(true)] out Symbol? symbol)
        => TryGetFirst(LookupCandidates(name), out symbol);

    /// <summary>
    /// Attempts to look up a symbol by name only in this scope (not parent scopes). When
    /// the name holds several candidates, returns the first declared; use
    /// <see cref="LookupLocalCandidates"/> to get all of them.
    /// </summary>
    public bool TryLookupLocal(string name, [NotNullWhen(true)] out Symbol? symbol)
        => TryGetFirst(LookupLocalCandidates(name), out symbol);

    /// <summary>
    /// Attempts to declare a symbol in this scope.
    /// Returns false if a symbol with the same name already exists.
    /// </summary>
    public bool TryDeclare(Symbol symbol) => TryDeclare(symbol.Name, symbol);

    /// <summary>
    /// Attempts to declare a symbol in this scope under <paramref name="name"/>,
    /// which may differ from the symbol's own name (e.g. a type alias).
    /// Returns false if a symbol with the same name already exists.
    /// </summary>
    protected bool TryDeclare(string name, Symbol symbol) => _symbols.TryAdd(name, [symbol]);

    /// <summary>
    /// Declares <paramref name="symbol"/> in this scope alongside any symbols already
    /// declared under its name, adding it to that name's candidates. The caller decides
    /// which declarations may share a name.
    /// </summary>
    public void AddCandidate(Symbol symbol)
    {
        ref var candidates = ref CollectionsMarshal.GetValueRefOrAddDefault(_symbols, symbol.Name, out var exists);
        candidates = exists ? candidates.Add(symbol) : [symbol];
    }

    /// <summary>
    /// Gets all symbols declared directly in this scope, including every candidate of a
    /// name that holds several.
    /// </summary>
    public IReadOnlyCollection<Symbol> GetDeclaredSymbols() => [.. _symbols.Values.SelectMany(static candidates => candidates)];

    private static bool TryGetFirst(ImmutableArray<Symbol> candidates, [NotNullWhen(true)] out Symbol? symbol)
    {
        symbol = candidates.IsEmpty ? null : candidates[0];
        return symbol is not null;
    }
}
