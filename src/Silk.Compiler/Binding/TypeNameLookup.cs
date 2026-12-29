using System.Collections.Immutable;
using Silk.Compiler.References;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a type that is written as a name, or as several separated by dots, means in a scope. Each case but <see cref="Unknown"/> and
/// <see cref="Found"/> is an error, which has not been reported yet.
/// </summary>
internal abstract record TypeNameLookup
{
    private TypeNameLookup()
    {
    }

    /// <summary>The names lead to a type.</summary>
    /// <param name="Types">The type itself, after those around it that are named before it.</param>
    internal sealed record Found(ImmutableArray<NamedType> Types) : TypeNameLookup;

    /// <summary>What the names mean depends on something that has been reported, or that is still to be found out.</summary>
    internal sealed record Unknown : TypeNameLookup;

    /// <summary>The names have type arguments.</summary>
    internal sealed record Generic : TypeNameLookup;

    /// <summary>The first name means a type in more than one place.</summary>
    /// <param name="First">What the first name means.</param>
    internal sealed record Ambiguous(TypeLookup First) : TypeNameLookup;

    /// <summary>One of the names means nested types of two unrelated interfaces.</summary>
    /// <param name="Index">The index of the name.</param>
    /// <param name="Nested">One of the types.</param>
    /// <param name="Other">The interface that has the other one.</param>
    internal sealed record AmbiguousNested(int Index, NamedType Nested, MetadataTypeSymbol Other) : TypeNameLookup;

    /// <summary>One of the names means nothing where it is looked for.</summary>
    /// <param name="Types">The types that the most names lead to, outermost first, if any.</param>
    /// <param name="Next">The index of the name after them, which means nothing.</param>
    /// <param name="IsFirstUnknown">Whether the first name alone means neither a type nor a namespace.</param>
    internal sealed record Missing(ImmutableArray<NamedType> Types, int Next, bool IsFirstUnknown) : TypeNameLookup;
}
