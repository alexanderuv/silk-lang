namespace Silk.Compiler.Syntax;

/// <summary>
/// Associativity of a binary operator: how operators of equal precedence group.
/// </summary>
internal enum Associativity
{
    /// <summary>Left-associative: <c>a op b op c</c> groups as <c>(a op b) op c</c>.</summary>
    Left,
    /// <summary>Right-associative: <c>a op b op c</c> groups as <c>a op (b op c)</c>.</summary>
    Right,
}
