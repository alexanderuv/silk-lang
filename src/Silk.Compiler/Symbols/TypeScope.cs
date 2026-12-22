namespace Silk.Compiler.Symbols;

/// <summary>
/// The scope of the members of a type, which code in its body names without <c>self</c>. It sits
/// between the parameters and locals of a method and the top-level declarations (rule 4.17.7).
/// </summary>
internal sealed class TypeScope(TopLevelScope topLevel) : Scope(topLevel);
