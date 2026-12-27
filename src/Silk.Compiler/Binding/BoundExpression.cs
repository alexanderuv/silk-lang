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
    /// Gets the value of this expression when it is known at compile time, of the type
    /// <see cref="Type"/>, or of that type without its <c>?</c>; otherwise <see langword="null"/>. Only literals,
    /// <c>null</c> among them, and literals converted implicitly to a numeric type or a nullable one, have one.
    /// </summary>
    public virtual ConstantValue? ConstantValue => null;

    /// <summary>
    /// Gets whether the value is held in a place that code can take the address of: a variable,
    /// a parameter, a field or an array element. A member of a struct in a place is used on the struct itself.
    /// </summary>
    public virtual bool IsPlace => false;

    /// <summary>
    /// Gets whether this is a place where a struct may change (rule 4.4): a <c>var</c>, an array
    /// element, or a field that can be assigned, of an object or of a struct that may change.
    /// </summary>
    public virtual bool IsMutablePlace => false;
}
