using System.Collections.Immutable;
using System.Diagnostics;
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
/// stack, because a chain of structs can be long. Only the paths of the errors are not linear: each
/// property on a cycle names the structs of the whole cycle.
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
    private readonly Action<StructSymbol>? _onVisit;
    private int _componentCount;

    private StructCycles(Action<StructSymbol>? onVisit) => _onVisit = onVisit;

    /// <summary>
    /// Finds the properties of <paramref name="structs"/> that make the struct that declares them
    /// contain itself, in source order. Each has the shortest path through it from that struct back
    /// to the same one, which is both the first and the last on the path.
    /// </summary>
    /// <param name="structs">The structs that the program declares.</param>
    /// <param name="onVisit">Called for each struct that the walk visits, so that a test can count them.</param>
    public static IEnumerable<(PropertySymbol Property, IReadOnlyList<StructSymbol> Path)> Find(
        IReadOnlyList<StructSymbol> structs, Action<StructSymbol>? onVisit = null)
    {
        var cycles = new StructCycles(onVisit);
        foreach (var type in structs)
        {
            if (!cycles._order.ContainsKey(type))
                cycles.Visit(type);
        }

        return structs
            .SelectMany(static type => PartsOf(type).Select(property => (Type: type, Property: property)))
            .Where(part => part.Property.Type is StructSymbol type && cycles._components[type] == cycles._components[part.Type])
            .Select(static part => (part.Property, PathThrough(part.Type, part.Property)));
    }

    /// <summary>
    /// Gets the properties whose values are inside a value of <paramref name="type"/>: those that are
    /// stored, but not that of a <c>vararg</c> parameter, which holds an array, nor one with the name of
    /// an earlier one, which has been reported.
    /// </summary>
    private static ImmutableArray<PropertySymbol> PartsOf(StructSymbol type)
    {
        var arrays = type.PrimaryConstructor is not { } constructor ? [] : constructor.Parameters
            .Zip(constructor.Properties)
            .Where(static pair => pair.First.IsVararg)
            .Select(static pair => pair.Second);
        return [.. type.StoredProperties.Except(arrays.OfType<PropertySymbol>()).DistinctBy(static property => property.Name)];
    }

    /// <summary>
    /// Finds the shortest path from <paramref name="type"/>, which declares <paramref name="property"/>
    /// and is on a cycle, through that property and back.
    /// </summary>
    private static IReadOnlyList<StructSymbol> PathThrough(StructSymbol type, PropertySymbol property)
    {
        var first = (StructSymbol)property.Type;
        Dictionary<StructSymbol, StructSymbol> previous = new() { [first] = type };
        Queue<StructSymbol> pending = new([first]);
        while (pending.TryDequeue(out var current))
        {
            if (current == type)
            {
                List<StructSymbol> path = [type];
                do
                    path.Add(current = previous[current]);
                while (current != type);
                path.Reverse();
                return path;
            }

            foreach (var part in PartsOf(current).Select(static property => property.Type).OfType<StructSymbol>())
            {
                if (previous.TryAdd(part, current))
                    pending.Enqueue(part);
            }
        }

        throw new UnreachableException($"'{type.Name}' is on a cycle, so '{first.Name}' contains it.");
    }

    /// <summary>
    /// Finds the components of <paramref name="start"/> and of every struct it contains.
    /// </summary>
    private void Visit(StructSymbol start)
    {
        // The structs from the start to the current one, each with its parts and the first one left to follow.
        Stack<(StructSymbol Type, ImmutableArray<PropertySymbol> Parts, int Next)> path = [];
        Enter(start);
        while (path.TryPop(out var current))
        {
            var (type, parts, next) = current;
            if (next == parts.Length)
            {
                Leave(type);
                continue;
            }

            path.Push((type, parts, next + 1));
            if (parts[next].Type is not StructSymbol part || _components.ContainsKey(part))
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
            _onVisit?.Invoke(type);
            _order.Add(type, _order.Count);
            _open.Push(type);
            _firsts.Push(type);
            path.Push((type, PartsOf(type), 0));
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
