using System.Collections.Immutable;
using Silk.Compiler.References;

namespace Silk.Compiler.Symbols;

/// <summary>
/// How the methods and properties of interfaces belong together, whether the program or another assembly declares them.
/// </summary>
internal static class InterfaceMembers
{
    /// <summary>
    /// Gets the interface members that <paramref name="member"/>, a method or property, implements, or overrides if it is one of
    /// an interface.
    /// </summary>
    public static IEnumerable<ValueSymbol> ImplementedBy(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.Implemented,
        ValueMemberSymbol property => property.Implemented,
        _ => [],
    };

    /// <summary>
    /// Gets the methods of another assembly that .NET matches for <paramref name="member"/>, a method or property of an
    /// interface: it or its accessors, or for an override those that it overrides.
    /// </summary>
    public static IEnumerable<MetadataMethod> SlotsOf(ValueSymbol member)
        => (member is ValueMemberSymbol { GetMethod: var getter, SetMethod: var setter } ? new[] { getter, setter }.OfType<FunctionSymbol>() : [(FunctionSymbol)member])
            .SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method))
            .OfType<MetadataMethod>();

    /// <summary>
    /// Gets <paramref name="member"/>, one of an interface, and all those among <paramref name="candidates"/>, members of the
    /// interfaces of one type, that .NET cannot implement apart from it, because one overrides the other or both override the
    /// same one. They have the same name and parameters.
    /// </summary>
    public static ImmutableArray<ValueSymbol> FindShared(ValueSymbol member, IEnumerable<ValueSymbol> candidates)
    {
        List<ValueSymbol> others = [.. candidates.Where(other => other != member && other.Name == member.Name)];
        var shared = ImmutableArray.CreateBuilder<ValueSymbol>();
        shared.Add(member);
        for (var i = 0; i < shared.Count; i++)
        {
            var current = shared[i];
            shared.AddRange(others.FindAll(AreShared));
            others.RemoveAll(AreShared);

            bool AreShared(ValueSymbol other) => ImplementedBy(current).Contains(other) || ImplementedBy(other).Contains(current);
        }

        return shared.DrainToImmutable();
    }
}
