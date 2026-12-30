using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax;

/// <summary>The nodes of a file that contain text which the parser abandoned.</summary>
internal sealed class BrokenNodes
{
    private readonly HashSet<SyntaxNode> _nodes = [];

    public static BrokenNodes In(SyntaxNode root)
    {
        var found = new BrokenNodes();
        found.Find(root);
        return found;
    }

    /// <summary>Gets whether <paramref name="node"/>, or a node in it, is one that the parser abandoned.</summary>
    public bool Contains(SyntaxNode node) => _nodes.Contains(node);

    private bool Find(SyntaxNode node)
    {
        var isBroken = node is ErrorNode or ErrorExpression;
        foreach (var child in node.Children)
            isBroken |= Find(child);
        if (isBroken)
            _nodes.Add(node);
        return isBroken;
    }
}
