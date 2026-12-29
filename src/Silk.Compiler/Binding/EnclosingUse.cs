using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The assignment, <c>&amp;</c> or call that a position is a part of.
/// </summary>
/// <param name="Syntax">The target of the assignment, the operand of the <c>&amp;</c>, or the call.</param>
/// <param name="Kind">What it does.</param>
internal readonly record struct EnclosingUse(Expression Syntax, UseKind Kind)
{
    /// <summary>
    /// Gets the member, element or variable that it assigns, passes or calls.
    /// </summary>
    public Expression Part => this is { Kind: UseKind.Call, Syntax: CallExpression { Callee: var callee } } ? callee : Binder.WithoutParentheses(Syntax);
}

/// <summary>How a member or element is used, if it is not read.</summary>
internal enum UseKind
{
    /// <summary>It is called.</summary>
    Call,

    /// <summary>It is assigned.</summary>
    Assignment,

    /// <summary>It is read and then assigned, as by <c>+=</c> and <c>++</c>.</summary>
    Update,

    /// <summary>It is passed with <c>&amp;</c>, so it is a variable, which a property is not, and can be assigned.</summary>
    Reference,
}
