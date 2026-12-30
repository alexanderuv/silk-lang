using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>The types whose members a .NET type has, in the levels that a call looks them up in.</summary>
/// <param name="Types">
/// The levels, innermost first. All the interfaces that an interface extends are one level, between its own and that of
/// <c>Object</c>.
/// </param>
/// <param name="TypeArguments">
/// The type arguments of each constructed base class, as <see cref="TypeIdentityProvider"/> gives them. The class
/// itself is in <paramref name="Types"/> as its generic definition.
/// </param>
/// <param name="Missing">The first of these types that the references do not have, if any.</param>
internal sealed record LookupLevels(
    ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Types,
    ImmutableDictionary<MetadataTypeSymbol, ImmutableArray<string>> TypeArguments,
    MemberObstacle? Missing)
{
    /// <summary>The level of the interfaces that an interface extends.</summary>
    public const int ExtendedInterfaces = 1;

    /// <summary>Gets the levels of a .NET type, or of the .NET class that a class extends, if there is one.</summary>
    public static LookupLevels? Of(NamedTypeSymbol type) => MetadataTypeSymbol.PartOf(type)?.LookupLevels;

    /// <summary>Gets the type arguments of a constructed base class, or none for any other type.</summary>
    public ImmutableArray<string> TypeArgumentsOf(MetadataTypeSymbol type) => TypeArguments.GetValueOrDefault(type, []);

    /// <summary>
    /// Finds the members of one name by level, innermost first. One with overrides is there once, at the level that
    /// first declares it, and a hidden one stays at its own level, with its <see cref="MetadataFunction.Hiders"/>.
    /// </summary>
    /// <param name="declaredBy">Gets the public members of the name that a type declares.</param>
    public ImmutableArray<ImmutableArray<TMember>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
        where TMember : MetadataFunction
    {
        ImmutableArray<ImmutableArray<TMember>> members = [.. Types.Select(level => level.SelectMany(declaredBy).ToImmutableArray())];

        // An override in an interface says itself what it overrides, so the interfaces of a level can be in any order.
        // Two that override the same member, but not each other, both stay.
        HashSet<FunctionSymbol> overriddenInInterfaces = [.. members.SelectMany(static level => level).SelectMany(static member => member.Implemented)];

        // From the outermost level in, so that what a member overrides is already there.
        List<Entry<TMember>> found = [];
        for (var level = Types.Length - 1; level >= 0; level--)
        {
            var declared = members[level]
                .Where(member => !overriddenInInterfaces.Contains(member))
                .Select(member => new Entry<TMember>(member.Implemented.Count == 0 ? level : ExtendedInterfaces, member, member));
            foreach (var entry in declared)
            {
                // The innermost one, since a member that another hides stays before it.
                var overridden = entry.Member.IsOverride ? found.FindLastIndex(other => HaveSameParameters(other, entry)) : -1;
                if (overridden < 0)
                {
                    // Also an override, if what it overrides is not public or not in the references.
                    found.Add(entry);
                }
                else
                {
                    // A call of either runs the override, so if a program cannot use that, such as one in a generic
                    // class, the call names the other, with the parameter names and defaults of the override.
                    var known = found[overridden];
                    found[overridden] = entry.Member.Obstacle is null || known.Member.Obstacle is not null
                        ? entry with { Level = known.Level }
                        : known with { Declaration = entry.Member };
                }
            }
        }

        // Of two members with the same parameters, one hides the other, unless neither is more derived, as with those
        // of two interfaces that a third extends.
        var named = found.ConvertAll(static entry => entry.Member == entry.Declaration ? entry.Member : (TMember)entry.Member.WithParametersOf(entry.Declaration));
        var levels = found
            .Select((entry, i) => (entry.Level, Member: found
                .Select((other, j) => (Other: other, Member: named[j]))
                .Where(hiding => IsMoreDerived(hiding.Other, entry) && HaveSameParameters(hiding.Other, entry))
                .Select(static hiding => (FunctionSymbol)hiding.Member)
                .ToImmutableArray() is { IsEmpty: false } hiders ? (TMember)named[i].HiddenBy(hiders) : named[i]))
            .ToLookup(static entry => entry.Level, static entry => entry.Member);
        return [.. Enumerable.Range(0, Types.Length).Select(level => levels[level].ToImmutableArray())];

        bool HaveSameParameters(Entry<TMember> first, Entry<TMember> second) => MemberSignatures.HaveSameParameters(first.Member, second.Member, this);

        static bool IsMoreDerived(Entry<TMember> member, Entry<TMember> other)
            => member.Level < other.Level || (member.Level == other.Level && member.Member.IsInMoreDerivedTypeThan(other.Member));
    }

    /// <param name="Level">The level, which for an override is that of the first declaration.</param>
    /// <param name="Member">The member that a call names.</param>
    /// <param name="Declaration">The most derived declaration, which names the parameters.</param>
    private readonly record struct Entry<TMember>(int Level, TMember Member, TMember Declaration)
        where TMember : MetadataFunction;
}
