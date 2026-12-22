namespace Silk.Compiler.Symbols;

/// <summary>
/// The scope of the names that a type gives its whole declaration, the header included: its type
/// parameters, and its members, which code in its body names without <c>self</c>. The members sit
/// between the parameters and locals of a method and the top-level declarations (rule 4.17.7).
/// </summary>
/// <param name="type">The type.</param>
/// <param name="enclosing">
/// Where the type is declared: the top level, or the body of a class. The members of that class need
/// an object of it, so their names alone mean nothing here (rule 4.6.6).
/// </param>
/// <param name="topLevel">The top level.</param>
internal sealed class TypeScope(DeclaredTypeSymbol type, Scope enclosing, TopLevelScope topLevel) : Scope(enclosing)
{
    /// <summary>Gets the type whose declaration it is the scope of.</summary>
    public DeclaredTypeSymbol Type { get; } = type;

    /// <inheritdoc/>
    protected override Scope ParentOfValues { get; } = topLevel;
}
