using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Finds the structs that contain themselves, directly or through other structs, which .NET cannot
/// lay out.
/// </summary>
/// <remarks>
/// Structs that contain each other form a strongly connected component of the graph whose edges are
/// the properties, so a property is on a cycle if both of its ends are in one component. The
/// components are found in one walk, with Gabow's path-based algorithm. The walk keeps its own
/// stack, because a chain of structs can be long.
/// </remarks>
internal sealed class StructCycles
{
    // The position of each visited struct in the order of the walk.
    private readonly Dictionary<StructSymbol, int> _order = [];
    // The component of each struct whose component is complete.
    private readonly Dictionary<StructSymbol, int> _components = [];
    // The visited structs without a component yet, and those of them that may be the first of one.
    private readonly Stack<StructSymbol> _open = [];
    private readonly Stack<StructSymbol> _firsts = [];
    private int _componentCount;

    private StructCycles()
    {
    }

    /// <summary>
    /// Finds the properties of <paramref name="structs"/> that make the struct that declares them
    /// contain itself, in source order.
    /// </summary>
    public static IEnumerable<PropertySymbol> Find(IReadOnlyList<StructSymbol> structs)
    {
        var cycles = new StructCycles();
        foreach (var type in structs)
        {
            if (!cycles._order.ContainsKey(type))
                cycles.Visit(type);
        }

        return structs
            .SelectMany(static type => type.Properties)
            .Where(property => property.Type is StructSymbol type && cycles._components[type] == cycles._components[property.DeclaringType]);
    }

    /// <summary>
    /// Finds the components of <paramref name="start"/> and of every struct it contains.
    /// </summary>
    private void Visit(StructSymbol start)
    {
        // The structs from the start to the current one, each with the properties left to follow.
        Stack<(StructSymbol Type, int NextProperty)> path = [];
        Enter(start);
        while (path.TryPop(out var current))
        {
            var (type, next) = current;
            if (next == type.Properties.Length)
            {
                Leave(type);
                continue;
            }

            path.Push((type, next + 1));
            if (type.Properties[next].Type is not StructSymbol part || _components.ContainsKey(part))
                continue;

            if (_order.TryGetValue(part, out var position))
            {
                // The structs entered since the part contain it, and it contains them.
                while (_order[_firsts.Peek()] > position)
                    _firsts.Pop();
            }
            else
            {
                Enter(part);
            }
        }

        void Enter(StructSymbol type)
        {
            _order.Add(type, _order.Count);
            _open.Push(type);
            _firsts.Push(type);
            path.Push((type, 0));
        }
    }

    /// <summary>
    /// Completes the component of <paramref name="type"/>, if it is the first struct of one: that
    /// is every open struct entered since.
    /// </summary>
    private void Leave(StructSymbol type)
    {
        if (_firsts.Peek() != type)
            return;

        _firsts.Pop();
        StructSymbol member;
        do
        {
            member = _open.Pop();
            _components.Add(member, _componentCount);
        }
        while (member != type);
        _componentCount++;
    }
}
