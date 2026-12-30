namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal enum BinaryOperatorKind
{
    Add,          // +
    Subtract,     // -
    Multiply,     // *
    Divide,       // /
    Modulo,       // %

    LessThan,     // <
    LessThanOrEqual,    // <=
    GreaterThan,  // >
    GreaterThanOrEqual, // >=

    Equals,       // ==
    NotEquals,    // !=
    ReferenceEquals,    // ===
    ReferenceNotEquals, // !==

    And,          // &&
    Or,           // ||

    NullCoalescing, // ??
}
