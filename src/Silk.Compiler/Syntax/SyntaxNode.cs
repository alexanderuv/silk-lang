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
    /// Gets the user-facing name of this kind of node, such as <c>class declaration</c>
    /// or <c>member access</c>, for use in diagnostics.
    /// </summary>
    public abstract string Description { get; }

    /// <summary>
    /// Gets <see cref="Description"/> with its indefinite article, such as
    /// <c>a class declaration</c> or <c>an 'if' expression</c>.
    /// </summary>
    public string DescriptionWithArticle =>
        $"{(Description.AsSpan().TrimStart('\'')[0] is 'a' or 'e' or 'i' or 'o' ? "an" : "a")} {Description}";

    /// <summary>
    /// Accepts a visitor for the visitor pattern.
    /// </summary>
    public abstract void Accept(SyntaxNodeVisitor visitor);

    /// <summary>
    /// Accepts a visitor that returns a value.
    /// </summary>
    public abstract T? Accept<T>(SyntaxNodeVisitor<T> visitor);
}
