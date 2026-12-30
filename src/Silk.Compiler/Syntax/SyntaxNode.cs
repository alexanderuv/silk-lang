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
    /// Gets the children of this node for traversal: the nodes its child-valued properties
    /// hold, in declaration order, which is source order.
    /// </summary>
    public IEnumerable<SyntaxNode> Children => SyntaxNodeChildren.Of(this);

    /// <summary>
    /// Gets whether this node or one in it is one that <paramref name="isMatch"/> accepts.
    /// </summary>
    public bool Contains(Func<SyntaxNode, bool> isMatch) => isMatch(this) || Children.Any(child => child.Contains(isMatch));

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

    public string DescriptionAtStart => $"{char.ToUpperInvariant(DescriptionWithArticle[0])}{DescriptionWithArticle.AsSpan(1)}";
}
