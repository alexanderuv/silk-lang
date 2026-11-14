using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Base class for all bound expressions.
/// </summary>
internal abstract class BoundExpression : BoundNode
{
    /// <summary>
    /// Gets the type of this expression.
    /// </summary>
    public abstract TypeSymbol Type { get; }

    /// <summary>
    /// Gets the value of this expression when it is known at compile time, boxed as the
    /// CLR type of <see cref="Type"/>; otherwise <see langword="null"/>. Only literals,
    /// and literals converted implicitly to a numeric type, have one.
    /// </summary>
    public virtual object? ConstantValue => null;
}
