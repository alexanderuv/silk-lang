using System.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// Finds the strongly connected components of a graph: the sets of nodes that all lead to each other.
/// An edge is on a cycle if both of its ends are in one component.
/// </summary>
/// <remarks>
/// The components are found in one walk, with Gabow's path-based algorithm. The walk of <see cref="Find"/> keeps its own
/// stack, because a chain of nodes can be long. Where the edges are known only while a node is worked on, the caller walks, and says when
/// it enters a node, reaches an open one, and leaves the node.
/// </remarks>
/// <typeparam name="TNode">The nodes, which are told apart by identity.</typeparam>
internal sealed class StronglyConnectedComponents<TNode>
    where TNode : class
{
    // The position of each visited node in the order of the walk.
    private readonly Dictionary<TNode, int> _order = [];
    // The component of each node whose component is complete.
    private readonly Dictionary<TNode, int> _components = [];
    // The visited nodes without a component yet, and those of them that may be the first of one.
    private readonly Stack<TNode> _open = [];
    private readonly Stack<TNode> _firsts = [];
    private int _componentCount;

    /// <summary>
    /// Gets the component of each of <paramref name="nodes"/> and of the nodes that they lead to, as a number.
    /// </summary>
    /// <param name="nodes">The nodes to start from.</param>
    /// <param name="successors">Gets the ends of the edges that start at a node.</param>
    /// <param name="onVisit">Called for each node that the walk visits, so that a test can count them.</param>
    public static IReadOnlyDictionary<TNode, int> Find(
        IEnumerable<TNode> nodes, Func<TNode, IEnumerable<TNode>> successors, Action<TNode>? onVisit = null)
    {
        var components = new StronglyConnectedComponents<TNode>();
        foreach (var node in nodes)
        {
            if (!components._order.ContainsKey(node))
                components.Visit(node, successors, onVisit);
        }

        return components._components;
    }

    /// <summary>
    /// Finds the components of <paramref name="start"/> and of every node that it leads to.
    /// </summary>
    private void Visit(TNode start, Func<TNode, IEnumerable<TNode>> successorsOf, Action<TNode>? onVisit)
    {
        // The nodes from the start to the current one, each with its successors and the first one left to follow.
        Stack<(TNode Node, TNode[] Successors, int Next)> path = [];
        Follow(start);
        while (path.TryPop(out var current))
        {
            var (node, successors, next) = current;
            if (next == successors.Length)
            {
                Leave(node);
                continue;
            }

            path.Push((node, successors, next + 1));
            var successor = successors[next];
            if (_components.ContainsKey(successor))
                continue;

            if (_order.ContainsKey(successor))
                Reach(successor);
            else
                Follow(successor);
        }

        void Follow(TNode node)
        {
            onVisit?.Invoke(node);
            Enter(node);
            path.Push((node, [.. successorsOf(node)], 0));
        }
    }

    /// <summary>
    /// Starts <paramref name="node"/>, which was not entered before.
    /// </summary>
    public void Enter(TNode node)
    {
        _order.Add(node, _order.Count);
        _open.Push(node);
        _firsts.Push(node);
    }

    /// <summary>
    /// Adds an edge from the node entered last that was not left to <paramref name="node"/>, whose component is not complete.
    /// </summary>
    public void Reach(TNode node)
    {
        Debug.Assert(!_components.ContainsKey(node), "The component is complete.");

        // The nodes entered since then lead to it, and it leads to them.
        while (_order[_firsts.Peek()] > _order[node])
            _firsts.Pop();
    }

    /// <summary>
    /// Gets whether the node entered last that was not left, <paramref name="node"/>, is in no component with another one so far.
    /// </summary>
    public bool IsAlone(TNode node) => _firsts.Peek() == node && _open.Peek() == node;

    /// <summary>
    /// Leaves <paramref name="node"/>, which completes its component if it is the first node of one: that is every
    /// open node entered since.
    /// </summary>
    /// <returns>The nodes of the component, or none if it is not complete.</returns>
    public IReadOnlyList<TNode> Leave(TNode node)
    {
        if (_firsts.Peek() != node)
            return [];

        _firsts.Pop();
        List<TNode> component = [];
        TNode member;
        do
        {
            member = _open.Pop();
            _components.Add(member, _componentCount);
            component.Add(member);
        }
        while (member != node);
        _componentCount++;
        return component;
    }
}
