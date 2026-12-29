using System.Collections.Immutable;
using Silk.Compiler.References;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a type that is written as a name, or as several separated by dots, means in a scope. Each case but <see cref="Found"/> and
/// <see cref="Unknown"/> is an error, which the lookup does not report.
/// </summary>
internal abstract record TypeNameLookup
{
    private TypeNameLookup()
    {
    }

    /// <summary>The names lead to a type.</summary>
    /// <param name="Types">The type itself, after those around it that are named before it.</param>
    public sealed record Found(ImmutableArray<NamedType> Types) : TypeNameLookup;

    /// <summary>What the names mean depends on something that is an error itself.</summary>
    public sealed record Unknown : TypeNameLookup;

    /// <summary>
    /// What the names mean depends on a header that is still being resolved. This happens only in a header that needs itself, so
    /// the supertypes of its type lead back to it.
    /// </summary>
    public sealed record Pending : TypeNameLookup;

    /// <summary>The names have type arguments.</summary>
    public sealed record Generic : TypeNameLookup;

    /// <summary>The first name means a type in more than one place.</summary>
    /// <param name="First">What the first name means.</param>
    public sealed record Ambiguous(TypeLookup First) : TypeNameLookup;

    /// <summary>One of the names means nested types of two unrelated interfaces.</summary>
    /// <param name="Index">The index of the name.</param>
    /// <param name="Nested">One of the types.</param>
    /// <param name="Other">The interface that has the other one.</param>
    public sealed record AmbiguousNested(int Index, NamedType Nested, MetadataTypeSymbol Other) : TypeNameLookup;

    /// <summary>One of the names means nothing where it is looked for.</summary>
    /// <param name="Types">The types that the most names lead to, outermost first, if any.</param>
    /// <param name="Next">The index of the name after them, which means nothing.</param>
    /// <param name="IsFirstMissing">Whether the first name alone means neither a type nor a namespace. There are no types then.</param>
    /// <param name="Hidden">What has the name there, if the code cannot use it.</param>
    /// <param name="IsGeneric">Whether a generic type has the name there, which no program can use yet.</param>
    /// <remarks>
    /// The last two are decided when the name is looked up. Once all headers are known, a class can use what its base class has, and a
    /// type on a cycle has fewer supertypes, so they would not say what was wrong.
    /// </remarks>
    public sealed record Missing(ImmutableArray<NamedType> Types, int Next, bool IsFirstMissing, HiddenMember? Hidden, bool IsGeneric) : TypeNameLookup;
}
