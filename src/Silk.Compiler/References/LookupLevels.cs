using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The types whose members a .NET type has, in the levels a call looks them up in.
/// </summary>
/// <param name="Types">
/// The levels, innermost first. A class or struct has one for itself and one for each type it
/// derives from. An interface has one for itself, one for all the interfaces it extends, and one
/// for <c>Object</c>. A constructed type is there as its generic definition.
/// </param>
/// <param name="TypeArguments">
/// The type arguments of each constructed base class, as <see cref="TypeIdentityProvider"/> gives them.
/// </param>
/// <param name="Missing">
/// The first of these types that the references do not have, whose members are therefore not
/// known, or <see langword="null"/> if they have them all.
/// </param>
internal sealed record LookupLevels(
    ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Types,
    ImmutableDictionary<MetadataTypeSymbol, ImmutableArray<string>> TypeArguments,
    MemberObstacle? Missing)
{
    /// <summary>
    /// The level of the interfaces that an interface extends, which first declare what an override in an interface overrides.
    /// </summary>
    public const int ExtendedInterfaces = 1;

    /// <summary>
    /// Gets the .NET classes that <paramref name="type"/> is or extends, whose type arguments the methods that it inherits are compared
    /// with, or <see langword="null"/> if there are none.
    /// </summary>
    public static LookupLevels? Of(NamedTypeSymbol type) => MetadataTypeSymbol.PartOf(type)?.LookupLevels;

    /// <summary>
    /// Gets the type arguments of <paramref name="type"/>, one of <see cref="Types"/>, or none if
    /// it is not a constructed base class.
    /// </summary>
    public ImmutableArray<string> TypeArgumentsOf(MetadataTypeSymbol type) => TypeArguments.GetValueOrDefault(type, []);

    /// <summary>
    /// Finds the members of one name by level, innermost first. A member that one of a more derived
    /// type hides, which has the same parameters, counts at its own level too, with that one among
    /// its <see cref="MetadataFunction.Hiders"/>: a call leaves it out where that one fits, as C#
    /// does. A member with overrides counts at the level that first declared it, and is there once:
    /// as the most derived declaration that a program can use, or as the most derived one if it can
    /// use none. Its parameter names and defaults are always those of the most derived one.
    /// An override in an interface of a Silk assembly says itself what it overrides, so the interfaces of a level can be
    /// in any order. Two that override the same member, but not each other, are both there.
    /// </summary>
    /// <param name="declaredBy">Gets the public members of the name that a type declares.</param>
    public ImmutableArray<ImmutableArray<TMember>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
        where TMember : MetadataFunction
    {
        ImmutableArray<ImmutableArray<TMember>> members = [.. Types.Select(level => level.SelectMany(declaredBy).ToImmutableArray())];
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
                    // A call of either runs the override, so one that a program cannot use, such as one
                    // in a generic class, leaves the other as the member that the call names.
                    var known = found[overridden];
                    found[overridden] = entry.Member.Obstacle is null || known.Member.Obstacle is not null
                        ? entry with { Level = known.Level }
                        : known with { Declaration = entry.Member };
                }
            }
        }

        // Two members with the same parameters are one that hides another, unless neither is more
        // derived, as with those of two interfaces that a third extends.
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

    /// <summary>
    /// A member found at a level.
    /// </summary>
    /// <param name="Level">The level, which for an override is that of the first declaration.</param>
    /// <param name="Member">The member that a call names.</param>
    /// <param name="Declaration">The most derived declaration, which names the parameters.</param>
    private readonly record struct Entry<TMember>(int Level, TMember Member, TMember Declaration)
        where TMember : MetadataFunction;
}
