namespace Silk.Compiler.Binding;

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
