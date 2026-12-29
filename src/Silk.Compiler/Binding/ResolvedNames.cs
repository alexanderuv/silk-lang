namespace Silk.Compiler.Binding;

/// <summary>
/// How far the names in imports and headers are resolved, in the order in which that happens.
/// </summary>
internal enum ResolvedNames
{
    /// <summary>None yet, so an import that needs a header waits.</summary>
    None,

    /// <summary>The imports, except those that wait. They are bound when a header needs them.</summary>
    Imports,

    /// <summary>The headers of all classes and interfaces too.</summary>
    Headers,
}
