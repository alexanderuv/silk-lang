namespace Silk.Compiler.Symbols;

/// <summary>
/// A function, or something with a value that is no variable, such as a property or a field. One at the top level has no
/// containing type.
/// </summary>
internal abstract class MemberSymbol : ValueSymbol;
