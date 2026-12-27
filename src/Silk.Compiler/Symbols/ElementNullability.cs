namespace Silk.Compiler.Symbols;

/// <summary>
/// What a .NET signature says about null for the elements of an array.
/// </summary>
internal enum ElementNullability
{
    /// <summary>No element is null, or they are of a value type.</summary>
    NotNull,

    /// <summary>An element may be null, as in a C# <c>string?[]</c>, or nothing is said about that (rule 7.16).</summary>
    Nullable,

    /// <summary>
    /// An element may be null, but arrays without nulls are taken too. Only the type that an
    /// argument for a <see cref="Nullable"/> .NET parameter, or a value assigned to such a .NET member, converts to has this
    /// (rule 10.1.4).
    /// </summary>
    NullableForArgument,
}
