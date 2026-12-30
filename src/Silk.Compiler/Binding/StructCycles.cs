using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Finds and reports the structs that contain themselves, directly or through other structs, which .NET cannot lay out.
/// </summary>
internal static class StructCycles
{
    /// <summary>Reports each property that makes a struct of the program contain itself.</summary>
    public static void Report(ProgramTypes types, DiagnosticBag diagnostics)
    {
        foreach (var (property, path) in Find([.. types.InOrder.OfType<StructSymbol>()]))
        {
            var names = new TypeNames(path);
            diagnostics.Report(
                DiagnosticDescriptors.Binder.StructContainsItself,
                property.NameSpan,
                names.Of(path[0]),
                string.Join(" -> ", path.Select(names.Of)));
        }
    }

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
        // A property is on a cycle if the structs at both its ends are in one component.
        var components = StronglyConnectedComponents<StructSymbol>.Find(
            structs, static type => PartsOf(type).Select(static property => property.Type.NonNullable).OfType<StructSymbol>(), onVisit);

        return structs
            .SelectMany(static type => PartsOf(type).Select(property => (Type: type, Property: property)))
            .Where(part => part.Property.Type.NonNullable is StructSymbol type && components[type] == components[part.Type])
            .Select(static part => (part.Property, PathThrough(part.Type, part.Property)));
    }

    /// <summary>
    /// Gets the properties whose values, nullable or not, are inside a value of <paramref name="type"/>: those that are
    /// stored, but not that of a <c>vararg</c> parameter, which holds an array, nor one with the name of
    /// an earlier one, which has been reported.
    /// </summary>
    private static ImmutableArray<PropertySymbol> PartsOf(StructSymbol type)
    {
        var arrays = type.PrimaryConstructor is not { } constructor ? [] : constructor.Parameters
            .Zip(constructor.Properties)
            .Where(static pair => pair.First.IsVararg)
            .Select(static pair => pair.Second);
        return
        [
            .. type.StoredProperties
                .Except(arrays.OfType<PropertySymbol>())
                .DistinctBy(static property => property.Name),
        ];
    }

    /// <summary>
    /// Finds the shortest path from <paramref name="type"/>, which declares <paramref name="property"/>
    /// and is on a cycle, through that property and back.
    /// </summary>
    private static IReadOnlyList<StructSymbol> PathThrough(StructSymbol type, PropertySymbol property)
    {
        var first = (StructSymbol)property.Type.NonNullable;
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

            foreach (var part in PartsOf(current).Select(static property => property.Type.NonNullable).OfType<StructSymbol>())
            {
                if (previous.TryAdd(part, current))
                    pending.Enqueue(part);
            }
        }

        throw new UnreachableException($"'{type.Name}' is on a cycle, so '{first.Name}' contains it.");
    }
}
