namespace Silk.Compiler.References;

/// <summary>
/// What a .NET member says about null for the value that it gives.
/// </summary>
internal enum ValueNullability
{
    /// <summary>The value is not null, or is of a value type.</summary>
    NotNull,

    /// <summary>The value may be null, or nothing is said about that.</summary>
    Nullable,
}
