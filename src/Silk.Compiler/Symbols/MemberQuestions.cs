using System.Collections.Immutable;
using Silk.Compiler.References;

namespace Silk.Compiler.Symbols;

/// <summary>
/// What two members have to do with each other.
/// </summary>
internal static class MemberQuestions
{
    /// <summary>
    /// Gets whether <paramref name="member"/> has a getter and a setter if <paramref name="other"/> has them. A method has neither.
    /// </summary>
    public static bool HasAccessorsOf(MemberSymbol member, MemberSymbol other)
        => (member.GetMethod is not null || other.GetMethod is null) && (member.HasSetter || !other.HasSetter);

    /// <summary>
    /// Gets whether one of <paramref name="first"/> and <paramref name="second"/>, two members of interfaces, can only be
    /// read and the other only be assigned, so that a use can mean each.
    /// </summary>
    public static bool HaveNoAccessorInCommon(MemberSymbol first, MemberSymbol second) => !HasAccessorsOf(first, second) && !HasAccessorsOf(second, first);

    /// <summary>
    /// Gets whether <paramref name="member"/> is <paramref name="method"/>, or a .NET property with that accessor.
    /// </summary>
    public static bool IsOrHasAccessor(MemberSymbol member, MetadataMethod method)
        => member == method || member is MetadataProperty { GetMethod: var getter, SetMethod: var setter } && (getter == method || setter == method);

    /// <summary>
    /// Gets the member of a class or struct that <paramref name="member"/>, one of an interface, is implemented by, as the
    /// pairs of methods that .NET matches: the methods themselves, or the accessors of the properties.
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
    /// Gets <paramref name="member"/>, one of an interface, and all those among <paramref name="candidates"/>, members of the
    /// interfaces of one type, that .NET cannot implement apart from it, because one overrides the other or both override the
    /// same one. They have the same name and parameters.
    /// </summary>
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
