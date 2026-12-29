using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for scopes in the symbol table. A scope keeps two namespaces: types, named
/// in type positions such as annotations, and values (variables, parameters, functions and
/// properties), named in expressions. A name can mean a type and a value at once, and
/// each lookup walks the scope chain in its own namespace only, so a value never hides a
/// type of the same name, nor a type a value.
/// </summary>
/// <remarks>
/// The value namespace maps each name to the set of values declared under it (its
/// candidates), so that one name can carry several declarations, such as function
/// overloads.
/// </remarks>
internal abstract class Scope(Scope? parent = null)
{
    private readonly Dictionary<string, TypeSymbol> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImmutableArray<ValueSymbol>> _values = new(StringComparer.Ordinal);
    private HashSet<string>? _failedFunctions;

    /// <summary>
    /// Gets the parent scope, or null if this is the global scope.
    /// </summary>
    public Scope? Parent { get; } = parent;

    /// <summary>
    /// Gets the innermost type whose declaration, the header included, code in this scope is in, or <see langword="null"/> at the
    /// top level.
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
    /// Gets the types whose bodies are around code in this scope, innermost first. Code in the header of a type is not in
    /// its body, so that type is not among them, although it is the <see cref="EnclosingType"/>.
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

    /// <summary>
    /// Gets the classes and interfaces, which can have or inherit nested types, among the <see cref="TypesAround"/>.
    /// </summary>
    public IEnumerable<DeclaredTypeSymbol> TypesWithNestedAround => TypesAround.Where(static type => type is not StructSymbol);

    /// <summary>
    /// Gets whether code in this scope is in the declaration of <paramref name="type"/>, the header included, or in a type nested
    /// in it.
    /// </summary>
    public bool IsIn(DeclaredTypeSymbol type) => EnclosingType?.SelfAndTypesAround.Contains(type) is true;

    /// <summary>
    /// Gets the scope where a value that this one does not declare is looked up next, which can be
    /// further out than <see cref="Parent"/>.
    /// </summary>
    protected virtual Scope? ParentOfValues => Parent;

    /// <summary>
    /// Gets the type named <paramref name="name"/> in the innermost scope, starting from
    /// this one and moving outward, that declares it, or null when no scope does.
    /// </summary>
    public TypeSymbol? LookupType(string name)
    {
        for (var scope = this; scope is not null; scope = scope.Parent)
        {
            if (scope._types.TryGetValue(name, out var type))
                return type;
        }

        return null;
    }

    /// <summary>
    /// Gets the type that this scope only (not parent scopes) declares under <paramref name="name"/>, or
    /// null when it declares none.
    /// </summary>
    public TypeSymbol? LookupLocalType(string name) => _types.GetValueOrDefault(name);

    /// <summary>
    /// Attempts to declare <paramref name="type"/> under its own name in this scope's type
    /// namespace. Returns false if a type of that name is already declared here.
    /// </summary>
    public bool TryDeclareType(TypeSymbol type) => TryDeclareType(type.Name, type);

    /// <summary>
    /// Attempts to declare <paramref name="type"/> in this scope's type namespace under
    /// <paramref name="name"/>, which may differ from the type's own name (e.g. an alias).
    /// Returns false if a type of that name is already declared here.
    /// </summary>
    public bool TryDeclareType(string name, TypeSymbol type) => _types.TryAdd(name, type);

    /// <summary>
    /// Gets the value named <paramref name="name"/> in the innermost scope, starting from
    /// this one and moving outward, that declares it, or null when no scope does. When that
    /// scope holds several candidates, returns the first declared; use
    /// <see cref="LookupValueCandidates"/> to get all of them.
    /// </summary>
    public ValueSymbol? LookupValue(string name)
        => LookupValueCandidates(name) is [var first, ..] ? first : null;

    /// <summary>
    /// Gets every value declared under <paramref name="name"/> in the innermost scope,
    /// starting from this one and moving outward, that declares it, in declaration order.
    /// Returns an empty array when no scope declares the name.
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
    /// Gets every value declared under <paramref name="name"/> in this scope only (not
    /// parent scopes), in declaration order. Returns an empty array when there is none.
    /// </summary>
    public ImmutableArray<ValueSymbol> LookupLocalValueCandidates(string name)
        => _values.GetValueOrDefault(name, []);

    /// <summary>
    /// Gets the names of the values that code in this scope can look up here and further out, in any order.
    /// </summary>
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

    /// <summary>
    /// Gets the names of the types that this scope and those further out declare, in any order.
    /// </summary>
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

    /// <summary>
    /// Attempts to declare <paramref name="value"/> in this scope's value namespace.
    /// Returns false if a value of the same name is already declared here.
    /// </summary>
    public bool TryDeclareValue(ValueSymbol value) => _values.TryAdd(value.Name, [value]);

    /// <summary>
    /// Declares <paramref name="value"/> in this scope's value namespace alongside any
    /// values already declared under its name, adding it to that name's candidates. The
    /// caller decides which declarations may share a name.
    /// </summary>
    public void AddValueCandidate(ValueSymbol value)
    {
        ref var candidates = ref CollectionsMarshal.GetValueRefOrAddDefault(_values, value.Name, out var exists);
        candidates = exists ? candidates.Add(value) : [value];
    }

    /// <summary>
    /// Records that this scope may declare a function named <paramref name="name"/> that has been reported
    /// as not yet supported, whatever values it declares under the name.
    /// </summary>
    public void AddFailedFunction(string name) => (_failedFunctions ??= new(StringComparer.Ordinal)).Add(name);

    /// <summary>
    /// Gets whether this scope, or one further out where values are looked up, may declare a function named
    /// <paramref name="name"/> that has been reported (see <see cref="AddFailedFunction"/>). A call of the
    /// name may mean that function, whatever else has the name.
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
