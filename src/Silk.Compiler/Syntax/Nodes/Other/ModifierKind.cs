namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Kinds of declaration modifiers.
/// </summary>
internal enum ModifierKind
{
    // Access modifiers
    Public,
    Private,
    Protected,
    Internal,

    // Inheritance modifiers
    Abstract,
    Final,
    Open,
    Sealed,
    Override,

    // Other modifiers
    Const,
    Mutating,
    Local,
    Operator,
    Infix,

    // Parameter modifiers
    Ref,
    Vararg,
}
