using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Base class for all bound tree nodes.
/// </summary>
internal abstract class BoundNode
{
    /// <summary>
    /// Gets the original syntax node this bound node was created from.
    /// </summary>
    public abstract SyntaxNode? Syntax { get; }

    /// <summary>
    /// Calls the method of <paramref name="visitor"/> for this node's type.
    /// </summary>
    public abstract TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor);
}
