using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// How the position an expression is bound in uses its value: whether the value is used
/// at all, and the type the position expects of it, if it expects one. An <c>if</c> or
/// <c>when</c> whose value is discarded is a statement, whose branches need no value and
/// need not unify; one whose value is used against an expected type takes that type,
/// each branch converted to it (and reported where it does not convert), so the integer
/// literals its branches end in are bound as that type.
/// </summary>
/// <param name="IsValueUsed">
/// Whether the value is used, rather than discarded. What parentheses hold, and the branches of
/// a ternary, must have a value even in an expression statement, so theirs count as used.
/// </param>
/// <param name="ExpectedType">
/// The type the position converts the value to, such as a local's declared type, or
/// <see langword="null"/> when the value takes its own type.
/// </param>
/// <param name="IsDiscardedInTheEnd">
/// Whether the expression is, or gives its value to, an expression statement, so that nothing
/// sees the value even where <paramref name="IsValueUsed"/> says that there must be one.
/// </param>
internal readonly record struct ExpressionUse(bool IsValueUsed, TypeSymbol? ExpectedType, bool IsDiscardedInTheEnd = false)
{
    /// <summary>
    /// Gets the use of an expression statement, whose value is discarded.
    /// </summary>
    public static ExpressionUse Discarded => new(IsValueUsed: false, ExpectedType: null, IsDiscardedInTheEnd: true);

    /// <summary>
    /// Gets the use of a value that takes its own type, such as an operand.
    /// </summary>
    public static ExpressionUse Value => new(IsValueUsed: true, ExpectedType: null);

    /// <summary>
    /// Gets the use of a value converted to <paramref name="type"/>.
    /// </summary>
    /// <param name="type">The type the value is converted to.</param>
    public static ExpressionUse Expecting(TypeSymbol type) => new(IsValueUsed: true, type);
}
