using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The types that a .NET type converts to: itself, those it derives from, and every interface that one of them
/// implements or extends.
/// </summary>
/// <param name="Types">The types. A constructed type is there as its generic definition.</param>
/// <param name="Missing">
/// The first of these types that the references do not have, if any. Its own supertypes are not known.
/// </param>
internal sealed record Supertypes(IReadOnlySet<MetadataTypeSymbol> Types, MemberObstacle? Missing);
