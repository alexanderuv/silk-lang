using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The names that some code can use. Types and values are looked up apart from each other, so that a value never hides
/// a type of the same name, nor a type a value.
/// </summary>
internal abstract class Scope(Scope? parent = null)
{
    private readonly Dictionary<string, TypeSymbol> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImmutableArray<ValueSymbol>> _values = new(StringComparer.Ordinal);
    private HashSet<string>? _failedFunctions;

    public Scope? Parent { get; } = parent;

    /// <summary>
    /// Gets the innermost type whose declaration, the header included, code in this scope is in.
    /// </summary>
    public DeclaredTypeSymbol? EnclosingType
    {
        get
        {
            for (var scope = this; scope is not null; scope = scope.Parent)
            {
                if (scope is TypeScope { Type: var type })
                    return type;
            }

            return null;
        }
    }

    /// <summary>
    /// Gets the types whose bodies are around code in this scope, innermost first. For code in the header of a type,
    /// that type is not among them, although it is the <see cref="EnclosingType"/>.
    /// </summary>
    public IEnumerable<DeclaredTypeSymbol> TypesAround
    {
        get
        {
            for (var scope = this; scope is not null; scope = scope.Parent)
            {
                if (scope is TypeBodyScope { Type: var type })
                    yield return type;
            }
        }
    }

    /// <summary>Gets those of the <see cref="TypesAround"/> that can have or inherit nested types.</summary>
    public IEnumerable<DeclaredTypeSymbol> TypesWithNestedAround => TypesAround.Where(static type => type is not StructSymbol);

    /// <summary>
    /// Gets whether code in this scope is in the declaration of the type, the header included, or of one nested in it.
    /// </summary>
    public bool IsIn(DeclaredTypeSymbol type) => EnclosingType?.SelfAndTypesAround.Contains(type) is true;

    /// <summary>
    /// Gets where a value that this scope does not declare is looked up next, which can be further out than
    /// <see cref="Parent"/>.
    /// </summary>
    protected virtual Scope? ParentOfValues => Parent;

    /// <summary>Finds a type in this scope or else in the closest one further out that declares the name.</summary>
    public TypeSymbol? LookupType(string name)
    {
        for (var scope = this; scope is not null; scope = scope.Parent)
        {
            if (scope._types.TryGetValue(name, out var type))
                return type;
        }

        return null;
    }

    /// <summary>Finds a type that this scope itself declares.</summary>
    public TypeSymbol? LookupLocalType(string name) => _types.GetValueOrDefault(name);

    public bool TryDeclareType(TypeSymbol type) => TryDeclareType(type.Name, type);

    /// <summary>Declares a type under a name that can be another than its own, such as an alias.</summary>
    /// <returns>Whether the name was free in this scope.</returns>
    public bool TryDeclareType(string name, TypeSymbol type) => _types.TryAdd(name, type);

    /// <summary>Finds the first of the <see cref="LookupValueCandidates"/>.</summary>
    public ValueSymbol? LookupValue(string name)
        => LookupValueCandidates(name) is [var first, ..] ? first : null;

    /// <summary>
    /// Finds every value with the name in the first scope that declares it, from this one on along
    /// <see cref="ParentOfValues"/>. They are in the order of their declarations.
    /// </summary>
    public ImmutableArray<ValueSymbol> LookupValueCandidates(string name)
    {
        for (var scope = this; scope is not null; scope = scope.ParentOfValues)
        {
            if (scope._values.TryGetValue(name, out var candidates))
                return candidates;
        }

        return [];
    }

    /// <summary>
    /// Finds every value with the name that this scope itself declares, in the order of their declarations.
    /// </summary>
    public ImmutableArray<ValueSymbol> LookupLocalValueCandidates(string name)
        => _values.GetValueOrDefault(name, []);

    /// <summary>Gets the names of the values that code in this scope can look up, in any order.</summary>
    public IEnumerable<string> NamesOfValues
    {
        get
        {
            for (var scope = this; scope is not null; scope = scope.ParentOfValues)
            {
                foreach (var name in scope._values.Keys)
                    yield return name;
            }
        }
    }

    /// <summary>Gets the names of the types of this scope and those further out, in any order.</summary>
    public IEnumerable<string> NamesOfTypes
    {
        get
        {
            for (var scope = this; scope is not null; scope = scope.Parent)
            {
                foreach (var name in scope._types.Keys)
                    yield return name;
            }
        }
    }

    public bool TryDeclareValue(ValueSymbol value) => _values.TryAdd(value.Name, [value]);

    /// <summary>
    /// Declares a value beside those that already have its name. The caller decides which ones may share a name.
    /// </summary>
    public void AddValueCandidate(ValueSymbol value)
    {
        ref var candidates = ref CollectionsMarshal.GetValueRefOrAddDefault(_values, value.Name, out var exists);
        candidates = exists ? candidates.Add(value) : [value];
    }

    /// <summary>Adds the name of a function that is reported as not supported.</summary>
    public void AddFailedFunction(string name) => (_failedFunctions ??= new(StringComparer.Ordinal)).Add(name);

    /// <summary>
    /// Gets whether a call of the name may mean a function that was reported, whatever else has the name.
    /// </summary>
    public bool MayMeanFailedFunction(string name)
    {
        for (var scope = this; scope is not null; scope = scope.ParentOfValues)
        {
            if (scope._failedFunctions?.Contains(name) is true)
                return true;
        }

        return false;
    }
}
