using Silk.Compiler.Diagnostics;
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

    /// <summary>Gets <see cref="Missing"/> with <paramref name="error"/>, or <see langword="null"/> if there is none.</summary>
    public static MemberLookup? MissingIf(Diagnostic? error) => error is null ? null : new Missing(error);

    /// <summary>The name means a member that the code can use.</summary>
    /// <param name="Member">A property, field or constant, or the first of the methods.</param>
    public sealed record Found(ValueSymbol Member) : MemberLookup;

    /// <summary>The name means no member that the code can use.</summary>
    /// <param name="Error">Says so, or what prevents the use of the one that has the name.</param>
    public sealed record Missing(Diagnostic Error) : MemberLookup;

    /// <summary>The name means several members, and nothing decides between them.</summary>
    /// <param name="Error">Names them.</param>
    public sealed record Ambiguous(Diagnostic Error) : MemberLookup;

    /// <summary>An error elsewhere, which has been reported, hides what the name means.</summary>
    public sealed record Unknown : MemberLookup;
}
