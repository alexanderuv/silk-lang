using System.Collections.Immutable;
using Silk.Compiler.References;

namespace Silk.Compiler.Symbols;

/// <summary>How two members relate to each other.</summary>
internal static class MemberQuestions
{
    /// <summary>Gets whether <paramref name="member"/> has each accessor that <paramref name="other"/> has.</summary>
    public static bool HasAccessorsOf(MemberSymbol member, MemberSymbol other)
        => (member.GetMethod is not null || other.GetMethod is null) && (member.HasSetter || !other.HasSetter);

    /// <summary>
    /// Gets whether one member can only be read and the other only be assigned, so that a use can mean each.
    /// </summary>
    public static bool HaveNoAccessorInCommon(MemberSymbol first, MemberSymbol second) => !HasAccessorsOf(first, second) && !HasAccessorsOf(second, first);

    /// <summary>Gets whether the member is the method, or a .NET property with that accessor.</summary>
    public static bool IsOrHasAccessor(MemberSymbol member, MetadataMethod method)
        => member == method || member is MetadataProperty { GetMethod: var getter, SetMethod: var setter } && (getter == method || setter == method);

    /// <summary>
    /// Gets an interface member and its implementation as the pairs of methods or accessors that .NET matches.
    /// </summary>
    public static IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> MethodsToMatch(MemberSymbol member, MemberSymbol implementation)
    {
        if (member is FunctionSymbol method)
            return [(method, (FunctionSymbol)implementation)];

        var (property, own) = ((ValueMemberSymbol)member, (ValueMemberSymbol)implementation);
        return new[] { (Member: property.GetMethod, Implementation: own.GetMethod), (Member: property.SetMethod, Implementation: own.SetMethod) }
            .Where(static pair => pair is { Member: not null, Implementation: not null })
            .Select(static pair => (pair.Member!, pair.Implementation!));
    }

    /// <summary>
    /// Gets an interface member and the candidates that .NET cannot implement apart from it, because one overrides the
    /// other or both override the same one.
    /// </summary>
    /// <param name="candidates">Members of the interfaces of one type.</param>
    public static ImmutableArray<MemberSymbol> FindShared(MemberSymbol member, IEnumerable<MemberSymbol> candidates)
    {
        List<MemberSymbol> others = [.. candidates.Where(other => other != member && other.Name == member.Name)];
        var shared = ImmutableArray.CreateBuilder<MemberSymbol>();
        shared.Add(member);
        for (var i = 0; i < shared.Count; i++)
        {
            var current = shared[i];
            shared.AddRange(others.FindAll(AreShared));
            others.RemoveAll(AreShared);

            bool AreShared(MemberSymbol other) => current.Implemented.Contains(other) || other.Implemented.Contains(current);
        }

        return shared.DrainToImmutable();
    }
}
