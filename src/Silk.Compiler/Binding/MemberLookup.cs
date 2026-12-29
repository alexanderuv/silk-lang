using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a lookup of a member of a type found. The lookup reports nothing: only the use that needs the member reports the error.
/// </summary>
internal abstract record MemberLookup
{
    private MemberLookup()
    {
    }

    /// <summary>Gets <see cref="Missing"/> with <paramref name="reason"/>, or <see langword="null"/> if there is none.</summary>
    public static MemberLookup? MissingIf(MissingMember? reason) => reason is null ? null : new Missing(reason);

    /// <summary>The name means a member that the code can use.</summary>
    /// <param name="Member">A property, field or constant, or the first of the methods.</param>
    public sealed record Found(ValueSymbol Member) : MemberLookup;

    /// <summary>The name means no member that the code can use.</summary>
    /// <param name="Reason">Why there is none.</param>
    public sealed record Missing(MissingMember Reason) : MemberLookup;

    /// <summary>The name means several members, and nothing decides between them.</summary>
    /// <param name="Members">They are, at least two.</param>
    public sealed record Ambiguous(ImmutableArray<ValueSymbol> Members) : MemberLookup;

    /// <summary>An error elsewhere, which has been reported, hides what the name means.</summary>
    public sealed record Unknown : MemberLookup;
}
