using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>What the objects of a class or struct run for a member of an interface, or why nothing does.</summary>
internal abstract record RunningMember
{
    private RunningMember()
    {
    }

    /// <summary>The member that runs, or <see langword="null"/> if none does, it is not known, or no program can name it.</summary>
    public MemberSymbol? Symbol => this switch
    {
        OfClass(var member) => member,
        Default(_, var member) => member,
        FromDotNet(var member) => member,
        _ => null,
    };

    /// <summary>A member of the type or of a base class, which can be explicit or abstract.</summary>
    public sealed record OfClass(MemberSymbol Member) : RunningMember;

    /// <summary>The body in an interface. <paramref name="Member"/> is <see langword="null"/> if no program can name it.</summary>
    public sealed record Default(NamedTypeSymbol Declaring, MemberSymbol? Member) : RunningMember;

    /// <summary>
    /// Several interfaces override the member, at least one explicitly, and none comes first. If none is explicit, the answer is a
    /// <see cref="Default"/> with the first.
    /// </summary>
    public sealed record Several(MemberSymbol First, MemberSymbol Second) : RunningMember;

    /// <summary>What the .NET base class implements, which the runtime finds by itself. No program may be able to name it.</summary>
    public sealed record FromDotNet(MemberSymbol? Member) : RunningMember;

    /// <summary>
    /// Nothing that fits, so a class that can be created has to implement the member. <paramref name="Rejected"/> comes closest, and
    /// <paramref name="Unusable"/> is its method that needs generic types.
    /// </summary>
    public sealed record None(ReasonNotToRun Reason, MemberSymbol? Rejected = null, MetadataMethod? Unusable = null) : RunningMember;

    /// <summary>Not known, because a conflict of the member with others has been reported.</summary>
    public sealed record Unknown : RunningMember;
}
