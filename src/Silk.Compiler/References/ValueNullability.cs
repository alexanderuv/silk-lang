namespace Silk.Compiler.References;

/// <summary>
/// What a .NET member says about null for the value that it gives (rules 10.1 and 10.1.1).
/// </summary>
internal enum ValueNullability
{
    /// <summary>The value is not null, or is of a value type.</summary>
    NotNull,

    /// <summary>The value may be null.</summary>
    Nullable,

    /// <summary>Nothing, so the value is of a platform type and may be null too (rule 7.16).</summary>
    Unannotated,
}
