namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for scopes in the symbol table.
/// </summary>
internal abstract class Scope
{
    private readonly Dictionary<string, Symbol> _symbols = new();

    protected Scope(Scope? parent = null)
    {
        Parent = parent;
    }

    /// <summary>
    /// Gets the parent scope, or null if this is the global scope.
    /// </summary>
    public Scope? Parent { get; }

    /// <summary>
    /// Attempts to look up a symbol by name in this scope or parent scopes.
    /// </summary>
    public bool TryLookup(string name, out Symbol? symbol)
    {
        if (_symbols.TryGetValue(name, out symbol))
            return true;

        if (Parent is not null)
            return Parent.TryLookup(name, out symbol);

        symbol = null;
        return false;
    }

    /// <summary>
    /// Attempts to look up a symbol by name only in this scope (not parent scopes).
    /// </summary>
    public bool TryLookupLocal(string name, out Symbol? symbol)
    {
        return _symbols.TryGetValue(name, out symbol);
    }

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
    protected bool TryDeclare(string name, Symbol symbol)
    {
        if (_symbols.ContainsKey(name))
            return false;

        _symbols[name] = symbol;
        return true;
    }

    /// <summary>
    /// Gets all symbols declared directly in this scope.
    /// </summary>
    public IEnumerable<Symbol> GetDeclaredSymbols() => _symbols.Values;
}
