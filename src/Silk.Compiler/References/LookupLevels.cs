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
    /// type hides, which has the same parameters, counts at its own level, so a call takes it only if
    /// the one that hides it does not fit, as in C#. It is left out when no program can use the one
    /// that hides it, when only one of them is static, or when both are of interfaces at one level. A member with overrides counts at the
    /// level that first declared it, and is there once: as the most derived declaration that a
    /// program can use, or as the most derived one if it can use none. Its parameter names and
    /// defaults are always those of the most derived one (rule 4.17.6).
    /// </summary>
    /// <param name="declaredBy">Gets the public members of the name that a type declares.</param>
    public ImmutableArray<ImmutableArray<TMember>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
        where TMember : MetadataFunction
    {
        // From the outermost level in, so that what a member overrides or hides is already there.
        List<Entry<TMember>> found = [];
        for (var level = Types.Length - 1; level >= 0; level--)
        {
            var declared = Types[level]
                .SelectMany(declaredBy)
                .Select(member => new Entry<TMember>(level, member, member, member.IdentifyParameters(TypeArgumentsOf(member.DeclaringType))))
                .ToList();

            // Only the interfaces that another extends share a level, and they may extend each other.
            if (Types[level].Length > 1)
                declared = [.. declared.Where(entry => !declared.Exists(other => IsInMoreDerivedType(other.Member, entry.Member) && HaveSameSignature(other, entry)))];

            foreach (var entry in declared)
            {
                // The innermost one, since a member that another hides stays before it.
                var overridden = entry.Member.IsOverride ? found.FindLastIndex(other => HaveSameSignature(other, entry)) : -1;
                if (overridden < 0)
                {
                    // Also an override, if what it overrides is not public or not in the references.
                    // A member that this one hides stays at its own level, which a call reaches only if
                    // this one does not fit it. It is left out when a program cannot use this one, or
                    // when only one of them is static, since a call that leaves this one out for that
                    // could then run the hidden member where C# runs this one.
                    found.RemoveAll(other => other.Level > entry.Level && HaveSameSignature(other, entry)
                        && (entry.Member.Obstacle is not null || IsStatic(entry.Member) != IsStatic(other.Member)));
                    found.Add(entry);
                }
                else
                {
                    // A call of either runs the override, so one that a program cannot use, such as one
                    // in a generic class, leaves the other as the member that the call names.
                    var named = found[overridden];
                    found[overridden] = entry.Member.Obstacle is null || named.Member.Obstacle is not null
                        ? entry with { Level = named.Level }
                        : named with { Declaration = entry.Member };
                }
            }
        }

        var levels = found.ToLookup(
            static entry => entry.Level,
            static entry => entry.Member == entry.Declaration ? entry.Member : (TMember)entry.Member.WithParametersOf(entry.Declaration));
        return [.. Enumerable.Range(0, Types.Length).Select(level => levels[level].ToImmutableArray())];

        static bool HaveSameSignature(Entry<TMember> first, Entry<TMember> second)
            => first.Member.Arity == second.Member.Arity && first.Parameters.SequenceEqual(second.Parameters);
    }

    /// <summary>
    /// A member found at a level.
    /// </summary>
    /// <param name="Level">The level, which for an override is that of the first declaration.</param>
    /// <param name="Member">The member that a call names.</param>
    /// <param name="Declaration">The most derived declaration, which names the parameters.</param>
    /// <param name="Parameters">The parameters of <paramref name="Member"/>, as <see cref="MetadataFunction.IdentifyParameters"/> gives them.</param>
    private readonly record struct Entry<TMember>(int Level, TMember Member, TMember Declaration, ImmutableArray<string> Parameters)
        where TMember : MetadataFunction;

    private static bool IsStatic(MetadataFunction member) => member is MetadataMethod { IsStatic: true };

    private static bool IsInMoreDerivedType(MetadataFunction member, MetadataFunction other)
        => member.DeclaringType != other.DeclaringType && member.DeclaringType.Supertypes.Types.Contains(other.DeclaringType);
}
