using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The members of an interface of a Silk assembly that override members of the interfaces that it extends, or implement them
/// explicitly (rules 4.10.4 and 4.10.6). To .NET they are no members of the interface, only other bodies for those that they
/// override, so they are put together again from the methods that Silk emits for them (runtime semantics 10.13).
/// </summary>
/// <param name="Methods">The methods that override others.</param>
/// <param name="Properties">The properties that override others.</param>
/// <param name="ExplicitMembers">The methods and properties that implement others explicitly.</param>
internal sealed record InterfaceOverrides(
    ImmutableArray<MetadataMethod> Methods, ImmutableArray<MetadataProperty> Properties, ImmutableArray<ValueSymbol> ExplicitMembers)
{
    private const string GetterPrefix = "get_";
    private const string SetterPrefix = "set_";

    /// <summary>
    /// Gets those of a type that has none.
    /// </summary>
    public static InterfaceOverrides None { get; } = new([], [], []);

    /// <summary>
    /// Gets whether <paramref name="method"/>, one that an interface of a Silk assembly declares, only has the body or the
    /// signature of an override. Its name is that of no member, because no name in Silk has a <c>$</c>.
    /// </summary>
    public static bool IsBody(MetadataMethod method) => method.Name.EndsWith(MethodSymbol.ForwarderSuffix, StringComparison.Ordinal);

    /// <summary>
    /// Finds the overrides of <paramref name="type"/>, an interface of a Silk assembly.
    /// </summary>
    /// <param name="type">The interface.</param>
    /// <param name="declared">Every method that it declares in metadata, whatever its visibility is.</param>
    public static InterfaceOverrides Find(MetadataTypeSymbol type, ImmutableArray<MetadataMethod> declared)
    {
        ImmutableArray<MetadataMethod> bodies = [.. declared.Where(IsBody)];
        if (bodies.IsEmpty)
            return None;

        ImmutableArray<ValueSymbol> inherited = [.. type.ExtendedInterfaces.SelectMany(static extended => extended.InstanceMembers)];
        HashSet<MetadataMethod> slots = [.. type.ExplicitImplementations.Select(static own => own.Overridden)];

        // The name of an explicit implementation has the interface in it. .NET gives a body for each member that belongs
        // together with the one that it names, and all others are for the overrides.
        var explicitMembers = ImmutableArray.CreateBuilder<ValueSymbol>();
        foreach (var target in inherited)
        {
            if (FindBodies(target, bodies, $"{target.ContainingType!.FullName}.") is not { IsEmpty: false } own)
                continue;

            var implemented = InterfaceMembers.FindShared(target, inherited);
            slots.ExceptWith(implemented.SelectMany(SlotsOf));
            explicitMembers.Add(Create(type, target, implemented, own, new ExplicitName(target.ContainingType.Name, target.ContainingType.FullName, target.Name)));
        }

        var methods = ImmutableArray.CreateBuilder<MetadataMethod>();
        var properties = ImmutableArray.CreateBuilder<MetadataProperty>();
        List<ValueSymbol> remaining = [.. inherited.Where(member => SlotsOf(member).Any(slots.Contains))];
        while (remaining is [var first, ..])
        {
            ImmutableArray<ValueSymbol> overridden = [.. remaining.Where(other => IsLike(other, first))];
            remaining.RemoveAll(overridden.Contains);
            if (FindBodies(first, bodies, "") is not { IsEmpty: false } own)
                continue;

            // The accessor that an override adds to the property has a slot of its own.
            if (first is ValueMemberSymbol)
                own = own with { Getter = own.Getter ?? FindAdded(GetterPrefix + first.Name), Setter = own.Setter ?? FindAdded(SetterPrefix + first.Name) };
            switch (Create(type, first, overridden, own, explicitName: null))
            {
                case MetadataMethod method:
                    methods.Add(method);
                    break;
                case MetadataProperty property:
                    properties.Add(property);
                    break;
            }
        }

        return new InterfaceOverrides(methods.DrainToImmutable(), properties.DrainToImmutable(), explicitMembers.DrainToImmutable());

        MetadataMethod? FindAdded(string accessor) => declared.FirstOrDefault(method => method.IsSpecialName && method.Name == accessor);
    }

    /// <summary>
    /// Finds the methods with the bodies of the override of <paramref name="member"/>, whose names start with
    /// <paramref name="prefix"/>.
    /// </summary>
    private static Bodies FindBodies(ValueSymbol member, ImmutableArray<MetadataMethod> bodies, string prefix)
    {
        return member is MetadataMethod method
            ? new Bodies(bodies.FirstOrDefault(body => IsNamed(body, method.Name) && HaveSameParameters(body, method)), null, null)
            : new Bodies(null, FindAccessor(GetterPrefix, parameterCount: 0), FindAccessor(SetterPrefix, parameterCount: 1));

        MetadataMethod? FindAccessor(string accessor, int parameterCount)
            => bodies.FirstOrDefault(body => body.Parameters.Count == parameterCount && IsNamed(body, accessor + member.Name));

        bool IsNamed(MetadataMethod body, string name) => body.Name == $"{prefix}{name}{MethodSymbol.ForwarderSuffix}";
    }

    /// <summary>
    /// Creates the member of <paramref name="type"/> that overrides or implements <paramref name="implemented"/>, of which
    /// <paramref name="first"/> is one.
    /// </summary>
    private static ValueSymbol Create(MetadataTypeSymbol type, ValueSymbol first, ImmutableArray<ValueSymbol> implemented, Bodies own, ExplicitName? explicitName)
    {
        if (own.Method is { } method)
        {
            ImmutableArray<FunctionSymbol> methods = [.. implemented.Cast<FunctionSymbol>()];
            return MetadataMethod.CreateOverride(method, first.Name, methods, [.. methods.Where(static other => other.Implemented.IsEmpty)], explicitName, isAccessor: false);
        }

        ImmutableArray<ValueMemberSymbol> properties = [.. implemented.Cast<ValueMemberSymbol>()];
        return MetadataProperty.CreateOverride(
            type,
            first.Name,
            own.Getter?.ReturnType ?? own.Setter!.Parameters[0].Type,
            CreateAccessor(own.Getter, GetterPrefix, static property => property.GetMethod),
            CreateAccessor(own.Setter, SetterPrefix, static property => property.SetMethod),
            properties,
            explicitName);

        MetadataMethod? CreateAccessor(MetadataMethod? body, string prefix, Func<ValueMemberSymbol, FunctionSymbol?> accessorOf)
        {
            if (body is null || !IsBody(body))
                return body;

            ImmutableArray<FunctionSymbol> slots = [.. properties.Select(accessorOf).OfType<FunctionSymbol>().Where(static accessor => accessor.CalledThrough.IsEmpty)];
            return MetadataMethod.CreateOverride(body, prefix + first.Name, implemented: [], slots, explicitName, isAccessor: true);
        }
    }

    /// <summary>
    /// Gets the methods that .NET matches for <paramref name="member"/>, a method or property of an interface: it or its
    /// accessors, or for an override those that it overrides.
    /// </summary>
    private static IEnumerable<MetadataMethod> SlotsOf(ValueSymbol member)
        => (member is ValueMemberSymbol { GetMethod: var getter, SetMethod: var setter } ? new[] { getter, setter }.OfType<FunctionSymbol>() : [(FunctionSymbol)member])
            .SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method))
            .OfType<MetadataMethod>();

    private static bool IsLike(ValueSymbol member, ValueSymbol other)
        => member.Name == other.Name
            && (member, other) switch
            {
                (MetadataMethod first, MetadataMethod second) => HaveSameParameters(first, second),
                _ => member is ValueMemberSymbol && other is ValueMemberSymbol,
            };

    private static bool HaveSameParameters(MetadataMethod first, MetadataMethod second)
        => first.Arity == second.Arity && first.IdentifyParameters([]).SequenceEqual(second.IdentifyParameters([]));

    /// <summary>
    /// The methods that have the bodies of a method, or of the accessors of a property.
    /// </summary>
    private readonly record struct Bodies(MetadataMethod? Method, MetadataMethod? Getter, MetadataMethod? Setter)
    {
        public bool IsEmpty => this is { Method: null, Getter: null, Setter: null };
    }
}
