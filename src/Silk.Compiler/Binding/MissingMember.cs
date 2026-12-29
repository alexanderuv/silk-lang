using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Why a name means no member that the code can use, as it was when the name was looked up. What an error says about it is up to the use.
/// </summary>
internal abstract record MissingMember
{
    private MissingMember()
    {
    }

    /// <summary>No type that was searched has a member of the name.</summary>
    /// <param name="Searched">
    /// These types: the one that the name is used on or in, the classes that it extends, the innermost first, and the interfaces that it has
    /// members from. A .NET type stands also for those that it inherits from. There are none for a name outside of any type.
    /// </param>
    public sealed record NotFound(ImmutableArray<NamedType> Searched) : MissingMember;

    /// <summary>The member is static but used through a value, or the other way around.</summary>
    /// <param name="IsStatic">Whether it is static. A nested type is used through its type, like a static member.</param>
    public sealed record OfOtherKind(bool IsStatic) : MissingMember;

    /// <summary>The member is not visible to the code.</summary>
    /// <param name="Member">The member.</param>
    /// <param name="Site">The use, which decides together with the visibility.</param>
    public sealed record Inaccessible(HiddenMember Member, UseSite Site) : MissingMember;

    /// <summary>No program can use the member.</summary>
    /// <param name="Declaring">The type that declares it, or that would.</param>
    /// <param name="Name">The member.</param>
    /// <param name="Obstacle">What prevents the use.</param>
    public sealed record Unusable(NamedTypeSymbol Declaring, string Name, MemberObstacle Obstacle) : MissingMember;

    /// <summary>The type has the member only through interfaces, because it is implemented explicitly.</summary>
    /// <param name="Members">The members of the interfaces, at least one.</param>
    public sealed record OnlyInInterfaces(ImmutableArray<MemberOfInterface> Members) : MissingMember;
}
