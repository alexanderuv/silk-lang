namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal enum UnaryOperatorKind
{
    Plus,              // +x
    Minus,             // -x
    Not,               // !x
    PrefixIncrement,   // ++x
    PrefixDecrement,   // --x

    PostfixIncrement,  // x++
    PostfixDecrement,  // x--
    NotNull,           // x!!
}
