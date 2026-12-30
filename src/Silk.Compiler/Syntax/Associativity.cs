namespace Silk.Compiler.Syntax;

/// <summary>How binary operators of equal precedence group.</summary>
internal enum Associativity
{
    /// <summary><c>a op b op c</c> is <c>(a op b) op c</c>.</summary>
    Left,
    /// <summary><c>a op b op c</c> is <c>a op (b op c)</c>.</summary>
    Right,
}
