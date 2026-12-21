namespace Silk.Compiler.Symbols;

/// <summary>
/// What a .NET signature says about null for the elements of an array.
/// </summary>
internal enum ElementNullability
{
    /// <summary>No element is null, or they are of a value type.</summary>
    NotNull,

    /// <summary>An element may be null, as in a C# <c>string?[]</c>.</summary>
    Nullable,

    /// <summary>Nothing, so the elements are of a platform type (rule 7.16.1).</summary>
    Unannotated,
}
