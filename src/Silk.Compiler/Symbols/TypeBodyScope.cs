namespace Silk.Compiler.Symbols;

/// <summary>
/// The scope of the types that the body of a type declares. The header is outside it (rule 4.6.6).
/// </summary>
/// <param name="type">The type whose body it is.</param>
/// <param name="members">The scope of the members of <paramref name="type"/>.</param>
internal sealed class TypeBodyScope(DeclaredTypeSymbol type, TypeScope members) : Scope(members)
{
    /// <summary>Gets the type whose body it is.</summary>
    public DeclaredTypeSymbol Type { get; } = type;
}
