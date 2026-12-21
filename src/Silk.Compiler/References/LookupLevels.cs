using System.Collections.Immutable;

namespace Silk.Compiler.References;

/// <summary>
/// The types whose members a .NET type has, in the levels a call looks them up in (rule 4.17.6).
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
    /// Gets the type arguments of <paramref name="type"/>, one of <see cref="Types"/>, or none if
    /// it is not a constructed base class.
    /// </summary>
    public ImmutableArray<string> TypeArgumentsOf(MetadataTypeSymbol type) => TypeArguments.GetValueOrDefault(type, []);

    /// <summary>
    /// Finds the members of one name by level, innermost first. A member that one of a more derived
    /// type hides, which has the same parameters, is left out. A member with overrides counts at the
    /// level that first declared it, and is there once: as the most derived declaration that a
    /// program can use, or as the most derived one if it can use none.
    /// </summary>
    /// <param name="declaredBy">Gets the public members of the name that a type declares.</param>
    public ImmutableArray<ImmutableArray<TMember>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
        where TMember : MetadataFunction
    {
        // From the outermost level in, so that what a member overrides or hides is already there.
        List<(int Level, TMember Member, ImmutableArray<string> Parameters)> found = [];
        for (var level = Types.Length - 1; level >= 0; level--)
        {
            var declared = Types[level]
                .SelectMany(declaredBy)
                .Select(member => (Level: level, Member: member, Parameters: member.IdentifyParameters(TypeArgumentsOf(member.DeclaringType))))
                .ToList();

            // Only the interfaces that another extends share a level, and they may extend each other.
            if (Types[level].Length > 1)
                declared = [.. declared.Where(entry => !declared.Exists(other => IsInMoreDerivedType(other.Member, entry.Member) && HaveSameSignature(other, entry)))];

            foreach (var entry in declared)
            {
                var overridden = entry.Member.IsOverride ? found.FindIndex(other => HaveSameSignature(other, entry)) : -1;
                if (overridden < 0)
                {
                    // Also an override, if what it overrides is not public or not in the references.
                    found.RemoveAll(other => other.Level > entry.Level && HaveSameSignature(other, entry));
                    found.Add(entry);
                }
                else if (entry.Member.Obstacle is null || found[overridden].Member.Obstacle is not null)
                {
                    // A call of either runs the override, so one that a program cannot use, such as one
                    // in a generic class, leaves the other as it is.
                    found[overridden] = entry with { Level = found[overridden].Level };
                }
            }
        }

        var levels = found.ToLookup(static entry => entry.Level, static entry => entry.Member);
        return [.. Enumerable.Range(0, Types.Length).Select(level => levels[level].ToImmutableArray())];

        static bool HaveSameSignature(
            (int Level, TMember Member, ImmutableArray<string> Parameters) first, (int Level, TMember Member, ImmutableArray<string> Parameters) second)
            => first.Member.Arity == second.Member.Arity && first.Parameters.SequenceEqual(second.Parameters);
    }

    private static bool IsInMoreDerivedType(MetadataFunction member, MetadataFunction other)
        => member.DeclaringType != other.DeclaringType && member.DeclaringType.Supertypes.Types.Contains(other.DeclaringType);
}
