namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Kinds of unary operators.
/// </summary>
internal enum UnaryOperatorKind
{
    // Prefix operators
    Plus,              // +x
    Minus,             // -x
    Not,               // !x
    PrefixIncrement,   // ++x
    PrefixDecrement,   // --x

    // Postfix operators
    PostfixIncrement,  // x++
    PostfixDecrement,  // x--
    NotNull,           // x!!
}
