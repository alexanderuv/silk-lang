using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Base class for all syntax nodes in the AST.
/// </summary>
internal abstract class SyntaxNode
{
    /// <summary>
    /// Gets the span of source text this node covers.
    /// </summary>
    public abstract TextSpan Span { get; }

    /// <summary>
    /// Gets the children of this node for traversal.
    /// </summary>
    public abstract IEnumerable<SyntaxNode> Children { get; }

    /// <summary>
    /// Accepts a visitor for the visitor pattern.
    /// </summary>
    public abstract void Accept(SyntaxNodeVisitor visitor);

    /// <summary>
    /// Accepts a visitor that returns a value.
    /// </summary>
    public abstract T? Accept<T>(SyntaxNodeVisitor<T> visitor);
}
