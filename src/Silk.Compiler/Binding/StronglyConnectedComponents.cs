namespace Silk.Compiler.Binding;

/// <summary>
/// Finds the strongly connected components of a graph: the sets of nodes that all lead to each other.
/// An edge is on a cycle if both of its ends are in one component.
/// </summary>
/// <remarks>
/// The components are found in one walk, with Gabow's path-based algorithm. The walk keeps its own
/// stack, because a chain of nodes can be long.
/// </remarks>
/// <typeparam name="TNode">The nodes, which are told apart by identity.</typeparam>
internal sealed class StronglyConnectedComponents<TNode>
    where TNode : class
{
    private readonly Func<TNode, IEnumerable<TNode>> _successors;
    private readonly Action<TNode>? _onVisit;
    // The position of each visited node in the order of the walk.
    private readonly Dictionary<TNode, int> _order = [];
    // The component of each node whose component is complete.
    private readonly Dictionary<TNode, int> _components = [];
    // The visited nodes without a component yet, and those of them that may be the first of one.
    private readonly Stack<TNode> _open = [];
    private readonly Stack<TNode> _firsts = [];
    private int _componentCount;

    private StronglyConnectedComponents(Func<TNode, IEnumerable<TNode>> successors, Action<TNode>? onVisit)
    {
        _successors = successors;
        _onVisit = onVisit;
    }

    /// <summary>
    /// Gets the component of each of <paramref name="nodes"/> and of the nodes that they lead to, as a number.
    /// </summary>
    /// <param name="nodes">The nodes to start from.</param>
    /// <param name="successors">Gets the ends of the edges that start at a node.</param>
    /// <param name="onVisit">Called for each node that the walk visits, so that a test can count them.</param>
    public static IReadOnlyDictionary<TNode, int> Find(
        IEnumerable<TNode> nodes, Func<TNode, IEnumerable<TNode>> successors, Action<TNode>? onVisit = null)
    {
        var components = new StronglyConnectedComponents<TNode>(successors, onVisit);
        foreach (var node in nodes)
        {
            if (!components._order.ContainsKey(node))
                components.Visit(node);
        }

        return components._components;
    }

    /// <summary>
    /// Finds the components of <paramref name="start"/> and of every node that it leads to.
    /// </summary>
    private void Visit(TNode start)
    {
        // The nodes from the start to the current one, each with its successors and the first one left to follow.
        Stack<(TNode Node, TNode[] Successors, int Next)> path = [];
        Enter(start);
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

            if (_order.TryGetValue(successor, out var position))
            {
                // The nodes entered since the successor lead to it, and it leads to them.
                while (_order[_firsts.Peek()] > position)
                    _firsts.Pop();
            }
            else
            {
                Enter(successor);
            }
        }

        void Enter(TNode node)
        {
            _onVisit?.Invoke(node);
            _order.Add(node, _order.Count);
            _open.Push(node);
            _firsts.Push(node);
            path.Push((node, [.. _successors(node)], 0));
        }
    }

    /// <summary>
    /// Completes the component of <paramref name="node"/>, if it is the first node of one: that is every
    /// open node entered since.
    /// </summary>
    private void Leave(TNode node)
    {
        if (_firsts.Peek() != node)
            return;

        _firsts.Pop();
        TNode member;
        do
        {
            member = _open.Pop();
            _components.Add(member, _componentCount);
        }
        while (member != node);
        _componentCount++;
    }
}
