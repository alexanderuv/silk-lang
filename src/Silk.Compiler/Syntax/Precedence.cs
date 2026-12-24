namespace Silk.Compiler.Syntax;

/// <summary>
/// Operator precedence levels for expression parsing.
/// Higher values bind tighter. Gaps allow future insertion without renumbering.
/// </summary>
/// <remarks>
/// The integer values are part of the public contract. Renumbering an existing
/// value is a breaking change; inserting a new value into one of the gaps is not.
/// Precedence values reflect the Silk language specification (see
/// <c>grammar/silk.ebnf</c>) — changes are language-version changes, not API changes.
/// </remarks>
internal enum Precedence
{
    /// <summary>No precedence; used as the floor when starting expression parsing.</summary>
    None = 0,
    /// <summary>Ternary conditional (<c>c ? a : b</c>); right-associative.</summary>
    Ternary = 15,
    /// <summary>Logical disjunction (<c>||</c>); left-associative.</summary>
    Disjunction = 30,
    /// <summary>Logical conjunction (<c>&amp;&amp;</c>); left-associative.</summary>
    Conjunction = 40,
    /// <summary>Equality (<c>==</c>, <c>!=</c>, <c>===</c>, <c>!==</c>); left-associative.</summary>
    Equality = 50,
    /// <summary>Comparison (<c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c>); left-associative.</summary>
    Comparison = 60,
    /// <summary>Type check (<c>is</c>, <c>!is</c>); left-associative.</summary>
    TypeCheck = 70,
    /// <summary>Containment (<c>in</c>, <c>!in</c>); left-associative. The grammar also has user-defined infix functions here.</summary>
    Containment = 80,
    /// <summary>
    /// Null coalescing (<c>??</c>); right-associative. Binds tighter than comparison, as in
    /// Kotlin and Swift, so <c>count ?? 0 > 5</c> is <c>(count ?? 0) > 5</c>.
    /// </summary>
    NullCoalescing = 83,
    /// <summary>
    /// Range (<c>...</c>, <c>..&lt;</c>); left-associative. Binds looser than additive,
    /// as in Kotlin and Swift, so <c>0...n-1</c> is <c>0...(n-1)</c>.
    /// </summary>
    Range = 85,
    /// <summary>Additive (<c>+</c>, <c>-</c>); left-associative.</summary>
    Additive = 90,
    /// <summary>Multiplicative (<c>*</c>, <c>/</c>, <c>%</c>); left-associative.</summary>
    Multiplicative = 110,
    /// <summary>Type cast (<c>as</c>, <c>as?</c>); left-associative.</summary>
    TypeCast = 120,
    /// <summary>Prefix unary (<c>+</c>, <c>-</c>, <c>!</c>, <c>++</c>, <c>--</c>); right-associative.</summary>
    Prefix = 130,
    /// <summary>
    /// Postfix unary (<c>++</c>, <c>--</c>, <c>!!</c>); left-associative. The grammar has one
    /// level for these and the <see cref="Call"/> forms. Two values parse the same way: a
    /// postfix form has no right operand, so <c>x++.Y</c> and <c>x.Y++</c> both chain left to right.
    /// </summary>
    Postfix = 140,
    /// <summary>Call, index, and member access (<c>()</c>, <c>[]</c>, <c>?[]</c>, <c>.</c>, <c>?.</c>); left-associative.</summary>
    Call = 150,
}
