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

    /// <summary>Gets whether the name is that of an import or a declaration that failed and has been reported.</summary>
    public bool IsErroneous => Types[0].Type == TypeSymbol.Error;
}

/// <summary>
/// The levels in which a type name, and the name of a call, are looked up, innermost first.
/// </summary>
internal enum LookupLevel
{
    /// <summary>
    /// The members of the type that the code is in, nested types included, and
    /// the types declared in a function and type parameters, which are all erroneous.
    /// </summary>
    Member,

    /// <summary>
    /// What the type inherits from the classes that it extends and from its interfaces, and the methods of <c>Any</c>
    /// that it inherits or overrides.
    /// </summary>
    Inherited,

    /// <summary>The types nested in the classes around the class or struct that the code is in.</summary>
    EnclosingType,

    /// <summary>What the program declares, and the types of the file's own namespace.</summary>
    Program,

    /// <summary>The types imported by name or alias.</summary>
    Import,

    /// <summary>The built-in types and functions.</summary>
    BuiltIn,

    /// <summary>The types of the imported namespaces.</summary>
    ImportedNamespace,

    /// <summary>The types of the namespace <c>System</c>.</summary>
    System,
}

/// <summary>
/// Where a name is found: the level, and for <see cref="LookupLevel.Inherited"/> how far out the class
/// is that has it.
/// </summary>
internal readonly record struct LookupPosition(LookupLevel Level, int Depth = 0) : IComparable<LookupPosition>
{
    /// <inheritdoc/>
    public int CompareTo(LookupPosition other) => (Level, Depth).CompareTo((other.Level, other.Depth));
}
