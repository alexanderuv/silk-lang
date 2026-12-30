namespace Silk.Compiler.Symbols;

/// <summary>
/// The scope of the type parameters and members of a type, for its whole declaration, the header included.
/// </summary>
internal sealed class TypeScope(DeclaredTypeSymbol type, Scope enclosing, TopLevelScope topLevel) : Scope(enclosing)
{
    public DeclaredTypeSymbol Type { get; } = type;

    // The members of an enclosing class need an object of it, so their names alone mean nothing here.
    protected override Scope ParentOfValues { get; } = topLevel;
}
