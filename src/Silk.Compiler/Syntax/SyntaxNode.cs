using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal abstract class SyntaxNode
{
    public abstract TextSpan Span { get; }

    /// <summary>Gets the nodes directly in this one, in source order, in which a node declares its properties.</summary>
    public IEnumerable<SyntaxNode> Children => SyntaxNodeChildren.Of(this);

    /// <summary>Gets whether <paramref name="isMatch"/> accepts this node or one in it.</summary>
    public bool Contains(Func<SyntaxNode, bool> isMatch) => isMatch(this) || Children.Any(child => child.Contains(isMatch));

    /// <summary>Gets what a diagnostic calls this kind of node, such as <c>class declaration</c>.</summary>
    public abstract string Description { get; }

    /// <summary>Gets <see cref="Description"/> after <c>a</c> or <c>an</c>.</summary>
    public string DescriptionWithArticle =>
        $"{(Description.AsSpan().TrimStart('\'')[0] is 'a' or 'e' or 'i' or 'o' ? "an" : "a")} {Description}";

    public string DescriptionAtStart => $"{char.ToUpperInvariant(DescriptionWithArticle[0])}{DescriptionWithArticle.AsSpan(1)}";
}
