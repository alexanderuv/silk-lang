namespace Silk.Compiler.Syntax;

/// <summary>How tightly an operator binds, where a higher value binds tighter.</summary>
internal enum Precedence
{
    /// <summary>
    /// Where parsing an expression starts. Assignment operators and <c>-></c> have it too, so they end the expression.
    /// </summary>
    None = 0,
    /// <summary><c>c ? a : b</c></summary>
    Ternary = 15,
    /// <summary><c>||</c></summary>
    Disjunction = 30,
    /// <summary><c>&amp;&amp;</c></summary>
    Conjunction = 40,
    /// <summary><c>==</c>, <c>!=</c>, <c>===</c>, <c>!==</c></summary>
    Equality = 50,
    /// <summary><c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c></summary>
    Comparison = 60,
    /// <summary><c>is</c>, <c>!is</c></summary>
    TypeCheck = 70,
    /// <summary><c>in</c>, <c>!in</c></summary>
    Containment = 80,
    /// <summary>
    /// <c>??</c>, which binds tighter than a comparison: <c>count ?? 0 > 5</c> is <c>(count ?? 0) > 5</c>.
    /// </summary>
    NullCoalescing = 83,
    /// <summary>
    /// <c>...</c>, <c>..&lt;</c>, which bind looser than <c>-</c>: <c>0...n-1</c> is <c>0...(n-1)</c>.
    /// </summary>
    Range = 85,
    /// <summary><c>+</c>, <c>-</c></summary>
    Additive = 90,
    /// <summary><c>*</c>, <c>/</c>, <c>%</c></summary>
    Multiplicative = 110,
    /// <summary><c>as</c>, <c>as?</c></summary>
    TypeCast = 120,
    /// <summary><c>+</c>, <c>-</c>, <c>!</c>, <c>++</c>, <c>--</c></summary>
    Prefix = 130,
    /// <summary>
    /// <c>++</c>, <c>--</c>, <c>!!</c>. The grammar has one level for these and <see cref="Call"/>, but two parse the
    /// same, because a postfix operator has no right operand.
    /// </summary>
    Postfix = 140,
    /// <summary><c>()</c>, <c>[]</c>, <c>?[]</c>, <c>.</c>, <c>?.</c></summary>
    Call = 150,
}
