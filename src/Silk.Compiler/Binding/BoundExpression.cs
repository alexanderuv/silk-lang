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
}
