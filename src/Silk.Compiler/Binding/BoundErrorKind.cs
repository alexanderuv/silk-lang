namespace Silk.Compiler.Binding;

/// <summary>
/// What a <see cref="BoundErrorExpression"/> stands for.
/// </summary>
internal enum BoundErrorKind
{
    /// <summary>An expression the binder rejected. The path goes on after it.</summary>
    Rejected,

    /// <summary>
    /// A statement the parser abandoned, or a missing body. Its outcome is unknown, and may be a jump
    /// out of a loop.
    /// </summary>
    AbandonedStatement,

    /// <summary>
    /// The branch that a conditional has no code for: the <c>else</c> that is missing where the value is used, or what a
    /// <c>when</c> over a value of an unknown type does when no entry matches. What it does, or whether it can be
    /// taken, is unknown, but it is no jump.
    /// </summary>
    MissingBranch,

    /// <summary>
    /// A condition, or what a loop iterates over, that the parser could not tell from the text after it. Which path
    /// is taken is unknown, but it is no jump.
    /// </summary>
    UnknownCondition,
}
