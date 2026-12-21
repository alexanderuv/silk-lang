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
/// <param name="Missing">
/// The first of these types that the references do not have, whose members are therefore not
/// known, or <see langword="null"/> if they have them all.
/// </param>
internal sealed record LookupLevels(ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Types, MemberObstacle? Missing)
{
    /// <summary>
    /// Finds the members of one name by level, innermost first. An override counts at the level
    /// that first declared the member, in place of every declaration it overrides. A member that
    /// one of a more derived type hides, which has the same parameters, is left out.
    /// </summary>
    /// <param name="declaredBy">Gets the public members of the name that a type declares.</param>
    public ImmutableArray<ImmutableArray<TMember>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
        where TMember : MetadataFunction
    {
        List<TMember>[] levels = [.. Types.Select(static _ => new List<TMember>())];

        // The members of the levels so far, and the overrides among them whose first declaration
        // is still to come, each with its own level.
        List<TMember> inner = [];
        List<(TMember Member, int Level)> overrides = [];

        for (var level = 0; level < levels.Length; level++)
        {
            var declared = Types[level].SelectMany(declaredBy).ToList();

            // Only the interfaces that another extends share a level, and they may extend each other.
            if (Types[level].Length > 1)
                declared = [.. declared.Where(member => !declared.Exists(other => IsInMoreDerivedType(other, member) && other.HasSameSignature(member)))];

            PlaceOverrides(level, declared, static (member, other) => member.HasSameSignature(other));
            PlaceOverrides(level, declared, static (member, other) => member.MayOverrideGeneric(other));

            declared.RemoveAll(member => inner.Exists(member.HasSameSignature));
            inner.AddRange(declared);
            foreach (var member in declared)
            {
                if (member.IsOverride)
                    overrides.Add((member, level));
                else
                    levels[level].Add(member);
            }
        }

        // What these override is not public, or in a type that the references do not have.
        foreach (var (member, level) in overrides)
            levels[level].Add(member);

        return [.. levels.Select(static level => level.ToImmutableArray())];

        // Takes the members that an inner override replaces out of those that a level declares, and
        // puts the override there if the member is the first declaration.
        void PlaceOverrides(int level, List<TMember> declared, Func<TMember, TMember, bool> isOverrideOf)
        {
            overrides.RemoveAll(entry =>
            {
                var index = declared.FindIndex(member => member.IsVirtual && isOverrideOf(entry.Member, member));
                if (index < 0)
                    return false;

                var isFirst = !declared[index].IsOverride;
                declared.RemoveAt(index);
                if (isFirst)
                    levels[level].Add(entry.Member);
                return isFirst;
            });
        }
    }

    private static bool IsInMoreDerivedType(MetadataFunction member, MetadataFunction other)
        => member.DeclaringType != other.DeclaringType && member.DeclaringType.Supertypes.Types.Contains(other.DeclaringType);
}
