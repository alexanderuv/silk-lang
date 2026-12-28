namespace Silk.Compiler.Binding;

/// <summary>
/// What a <see cref="BoundErrorExpression"/> stands for.
/// </summary>
internal enum BoundErrorKind
{
    /// <summary>An expression the binder rejected. The path goes on after it, unless a jump in it ends the path.</summary>
    Rejected,

    /// <summary>
    /// A statement the parser abandoned, a missing body, a jump out of a <c>finally</c> block, a <c>try</c> that is not supported yet, or
    /// a rejected call of a function that may never return.
    /// Its outcome is unknown, and may be a jump out of a loop.
    /// </summary>
    AbandonedStatement,

    /// <summary>
    /// What a <c>when</c> over a value of an unknown type does when no entry matches. Whether that can
    /// happen is unknown, but it is no jump.
    /// </summary>
    UnmatchedWhen,

    /// <summary>
    /// The <c>else</c> that a conditional needs, because its value is used, and does not have. The path goes on
    /// after it, and it may have assigned anything.
    /// </summary>
    MissingElse,

    /// <summary>
    /// A condition, or what a loop iterates over, that the parser could not tell from the text after it. Which path
    /// is taken is unknown, but it is no jump.
    /// </summary>
    UnknownCondition,
}
