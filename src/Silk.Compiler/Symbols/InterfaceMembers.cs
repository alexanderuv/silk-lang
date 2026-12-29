using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;

namespace Silk.Compiler.Symbols;

/// <summary>
/// What methods and properties have in common, and how those of interfaces belong together, whether the program or another
/// assembly declares them.
/// </summary>
internal static class InterfaceMembers
{
    /// <summary>
    /// Gets the return type of a method, or the type of a property.
    /// </summary>
    public static TypeSymbol TypeOf(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.ReturnType,
        ValueMemberSymbol property => property.Type,
        _ => throw new UnreachableException($"'{member.Name}' is neither a method nor a property."),
    };

    /// <summary>
    /// Gets whether a method or property says that its value is never a null reference.
    /// </summary>
    public static bool IsNeverNull(ValueSymbol member) => member is FunctionSymbol { IsNeverNull: true } or ValueMemberSymbol { IsNeverNull: true };

    /// <summary>
    /// Gets whether the value of a method or property of the type <paramref name="type"/> is a reference that may be null.
    /// </summary>
    public static bool MayBeNull(ValueSymbol member, TypeSymbol type) => member switch
    {
        FunctionSymbol function => function.MayBeNull(type),
        ValueMemberSymbol property => property.MayBeNull(type),
        _ => throw new UnreachableException($"'{member.Name}' is neither a method nor a property."),
    };

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of an interface that a .NET class leaves out (see <see cref="MetadataMethod.IsLeftOut"/>).
    /// </summary>
    public static bool IsLeftOut(ValueSymbol? member) => member is MetadataMethod { IsLeftOut: true } or MetadataProperty { IsLeftOut: true };

    /// <summary>
    /// Gets the property that <paramref name="member"/> is if it is an indexer, or the member itself.
    /// </summary>
    public static ValueSymbol PropertyOf(ValueSymbol member) => member is MetadataIndexer { Property: var property } ? property : member;

    /// <summary>
    /// Gets whether <paramref name="member"/> can be read.
    /// </summary>
    public static bool HasGetter(ValueSymbol member) => PropertyOf(member) is ValueMemberSymbol { GetMethod: not null };

    /// <summary>
    /// Gets whether <paramref name="member"/> can be assigned.
    /// </summary>
    public static bool HasSetter(ValueSymbol member) => PropertyOf(member) is ValueMemberSymbol { HasSetter: true };

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of .NET that no Silk compiler emitted, so that its nulls only mean what its own language checks.
    /// </summary>
    public static bool IsOfOtherLanguage(ValueSymbol member)
        => member.ContainingType is { IsFromSilk: false };

    /// <summary>
    /// Gets <paramref name="member"/> itself if it is a method, or its accessors.
    /// </summary>
    public static IEnumerable<FunctionSymbol> MethodsOf(ValueSymbol member)
        => PropertyOf(member) is ValueMemberSymbol { GetMethod: var getter, SetMethod: var setter } ? new[] { getter, setter }.OfType<FunctionSymbol>() : [(FunctionSymbol)member];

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
        => MethodsOf(member).SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method))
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
