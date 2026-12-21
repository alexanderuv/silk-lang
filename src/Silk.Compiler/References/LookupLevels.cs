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
internal sealed record LookupLevels(ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Types, MemberObstacle? Missing);
