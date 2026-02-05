namespace Silk.Compiler.Syntax.Internal;

/// <summary>
/// Operator precedence levels for expression parsing.
/// Higher values bind tighter. Gaps allow future insertion without renumbering.
/// </summary>
public enum Precedence
{
    None = 0,
    Assignment = 10,      // = += -= *= /= %= (right-associative)
    Elvis = 20,           // ?: (right-associative)
    Disjunction = 30,     // || (left-associative)
    Conjunction = 40,     // && (left-associative)
    Equality = 50,        // == != === !== (left-associative)
    Comparison = 60,      // < > <= >= (left-associative)
    TypeCheck = 70,       // is !is (left-associative)
    Containment = 80,     // in !in (left-associative)
    Additive = 90,        // + - (left-associative)
    Range = 100,          // ... ..< (left-associative) - binds tighter than additive in Silk
    Multiplicative = 110, // * / % (left-associative)
    TypeCast = 120,       // as as? (left-associative)
    Prefix = 130,         // + - ! ++ -- (right-associative)
    Postfix = 140,        // ++ -- !! (left-associative)
    Call = 150,           // () [] . ?. (left-associative)
}
