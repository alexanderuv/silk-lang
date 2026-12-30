namespace Silk.Compiler.Symbols;

/// <summary>The scope of the types that the body of a type declares. The header is outside it.</summary>
internal sealed class TypeBodyScope(DeclaredTypeSymbol type, TypeScope members) : Scope(members)
{
    public DeclaredTypeSymbol Type { get; } = type;
}
