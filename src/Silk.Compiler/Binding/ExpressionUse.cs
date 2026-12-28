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
/// <param name="AllowsMixedBranches">
/// Whether the branches of a conditional, or the operands of a <c>??</c>, need no common type. Without one, the conditional or
/// <c>??</c> has type <c>Any</c>, or <c>Any?</c> if what it gives may be null, and each branch or operand keeps its own type
/// until it is converted to that.
/// </param>
internal readonly record struct ExpressionUse(bool IsValueUsed, TypeSymbol? ExpectedType, bool AllowsMixedBranches = false)
{
    /// <summary>
    /// Gets the type that a member with a leading dot, <c>.Monday</c>, is one of (rule 5.5.13), or
    /// <see langword="null"/> when nothing says which. It is the <see cref="ExpectedType"/> unless the
    /// value is only compared with one of that type, and takes its own type.
    /// </summary>
    public TypeSymbol? MemberType { get => field ?? ExpectedType; init; }

    /// <summary>
    /// Gets whether a conditional or <c>??</c> takes the common type of its branches where they have one, although
    /// <see cref="ExpectedType"/> is <c>String</c> or <c>String?</c>. That is so in an operand of a <c>??</c>, which may become text
    /// (rule 7.6.1).
    /// </summary>
    public bool PrefersCommonType { get; init; }

    /// <summary>
    /// Gets whether the operands of a <c>??</c> keep their types even beside a string, as where a call looks for an overload that
    /// takes them as they are (rule 7.6.1).
    /// </summary>
    public bool KeepsOperands { get; init; }

    /// <summary>
    /// Gets whether the value is meant to be a <c>Bool</c>: that of a condition, an operand of <c>!</c> or <c>&amp;&amp;</c>, or one where
    /// a <c>Bool</c> is expected. It only decides which notes an error gets.
    /// </summary>
    public bool IsCondition { get => field || ExpectedType?.NonNullable == TypeSymbol.Bool; init; }

    /// <summary>
    /// Gets whether it is not known that a <c>Bool</c>, which a <c>||</c> or <c>&amp;&amp;</c> gives, fits here, so that its operands are no
    /// conditions either. A condition is always clear.
    /// </summary>
    public bool IsUnclear { get => (field || MemberType == TypeSymbol.Error) && !IsCondition; init; }

    /// <summary>
    /// Gets whether the value is a <c>||</c> or <c>&amp;&amp;</c> that gives a variable or property without a written type its type, so that a
    /// <c>Bool</c> fits. It only decides which notes an error gets.
    /// </summary>
    public bool IsInitializer { get => field && ExpectedType is null; init; }

    /// <summary>
    /// Gets the use of an expression statement, whose value is discarded.
    /// </summary>
    public static ExpressionUse Discarded => new(IsValueUsed: false, ExpectedType: null);

    /// <summary>
    /// Gets the use of a value that takes its own type, such as an operand.
    /// </summary>
    public static ExpressionUse Value => new(IsValueUsed: true, ExpectedType: null);

    /// <summary>
    /// Gets the use of a condition, which takes its own type too.
    /// </summary>
    public static ExpressionUse Condition => Value with { IsCondition = true };

    /// <summary>
    /// Gets the use of a value that takes its own type, where it <see cref="IsUnclear"/> whether a <c>Bool</c> fits.
    /// </summary>
    public static ExpressionUse Unclear => Value with { IsUnclear = true };

    /// <summary>
    /// Gets the use of the value that <c>Print</c> writes, which takes its own type. A
    /// conditional whose branches have no common type is a value too, and so is a <c>??</c> with such operands (rule 3.12.3).
    /// </summary>
    public static ExpressionUse Printed => Value with { AllowsMixedBranches = true };

    /// <summary>
    /// Gets the use of a value converted to <paramref name="type"/>.
    /// </summary>
    /// <param name="type">The type the value is converted to.</param>
    public static ExpressionUse Expecting(TypeSymbol type) => new(IsValueUsed: true, type);

    /// <summary>
    /// Gets the use of the value that the type of <paramref name="member"/> is inferred from. An explicit implementation
    /// takes the type of the interface member instead (rule 4.10.6), which is not known if its own type is still to be inferred.
    /// </summary>
    /// <param name="member">The function or property.</param>
    public static ExpressionUse Inferring(ValueSymbol member)
        => member is MethodSymbol { ExplicitName: not null } or PropertySymbol { ExplicitName: not null } ? Expecting(TypeSymbol.Error) : Value;

    /// <summary>
    /// Gets the use of a value that takes its own type and is compared with one of
    /// <paramref name="type"/>, such as an operand of <c>==</c>.
    /// </summary>
    /// <param name="type">The type of the other value.</param>
    public static ExpressionUse ComparedWith(TypeSymbol type) => Value with { MemberType = type };

    /// <summary>
    /// Gets the use of a value in a place that has been reported, such as one that a
    /// constructor returns. It takes its own type, and is bound only for its own errors.
    /// </summary>
    public static ExpressionUse Misplaced => Value with { MemberType = TypeSymbol.Error };
}
