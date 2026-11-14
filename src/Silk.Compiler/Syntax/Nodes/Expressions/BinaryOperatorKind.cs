namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Kinds of binary operators.
/// </summary>
internal enum BinaryOperatorKind
{
    // Arithmetic
    Add,          // +
    Subtract,     // -
    Multiply,     // *
    Divide,       // /
    Modulo,       // %

    // Comparison
    LessThan,     // <
    LessThanOrEqual,    // <=
    GreaterThan,  // >
    GreaterThanOrEqual, // >=

    // Equality
    Equals,       // ==
    NotEquals,    // !=
    ReferenceEquals,    // ===
    ReferenceNotEquals, // !==

    // Logical
    And,          // &&
    Or,           // ||

    // Range
    RangeInclusive,   // ...
    RangeExclusive,   // ..<

    // Elvis (null coalescing)
    Elvis,        // ?:
}
