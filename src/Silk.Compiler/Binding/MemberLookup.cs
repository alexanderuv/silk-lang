using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a lookup of a member of a type, or of a name alone in a body, found. The lookup reports nothing: only the use that needs the member
/// reports the error.
/// </summary>
internal abstract record MemberLookup
{
    private MemberLookup()
    {
    }

    /// <summary>
    /// Gets whether a member that is not known, because of an error elsewhere, may be meant instead. That is so only of a name alone that is
    /// missing in the types around the code. It may then mean what is found further out, or a type, or that member, which would hide them.
    /// </summary>
    public bool MayBeHidden { get; init; }

    /// <summary>Gets what the name means, or the first of several members, which a use still has to report as ambiguous.</summary>
    public ValueSymbol? First => this switch
    {
        Found { Member: var member } => member,
        Ambiguous { Members: var members } => members[0],
        _ => null,
    };

    /// <summary>Gets <see cref="Missing"/> with <paramref name="reason"/>, or <see langword="null"/> if there is none.</summary>
    public static MemberLookup? MissingIf(MissingMember? reason) => reason is null ? null : new Missing(reason);

    /// <summary>The name means a member that the code can use.</summary>
    /// <param name="Member">A property, field or constant, the first of the methods, or for a name alone also a local or parameter.</param>
    public sealed record Found(ValueSymbol Member) : MemberLookup;

    /// <summary>The name means no member that the code can use.</summary>
    /// <param name="Reason">Why there is none.</param>
    public sealed record Missing(MissingMember Reason) : MemberLookup;

    /// <summary>The name means several members, and nothing decides between them.</summary>
    /// <param name="Members">They are, at least two.</param>
    public sealed record Ambiguous(ImmutableArray<MemberSymbol> Members) : MemberLookup;

    /// <summary>An error elsewhere, which has been reported, hides what the name means.</summary>
    public sealed record Unknown : MemberLookup;
}
