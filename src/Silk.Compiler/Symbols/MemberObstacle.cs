namespace Silk.Compiler.Symbols;

/// <summary>
/// Why a program cannot use a .NET member, which is then never a candidate in a call.
/// </summary>
/// <param name="Rank">
/// How far the member is from being usable. Of several obstacles, a member has the one with the
/// highest rank, and of several members, an error is about the one with the lowest.
/// </param>
/// <param name="Text">The missing feature, the reason in words, or the full name of the missing type.</param>
/// <param name="Assembly">The assembly of the missing type.</param>
internal sealed record MemberObstacle(MemberObstacleKind Kind, int Rank, string Text, string? Assembly = null)
{
    public static MemberObstacle SeparateParamsArguments { get; } = Needs(0, "separate arguments for 'params'");

    public static MemberObstacle Delegates { get; } = Needs(1, "delegates");

    public static MemberObstacle Events { get; } = Needs(2, "events");

    /// <summary>A generic type other than those with an obstacle of their own.</summary>
    public static MemberObstacle GenericTypes { get; } = Needs(3, "generic types");

    public static MemberObstacle GenericMethods { get; } = Needs(4, "generic methods");

    public static MemberObstacle RefReturns { get; } = Needs(5, "'ref' returns");

    public static MemberObstacle RefStructs { get; } = Needs(6, "'ref struct' types");

    /// <summary>A constructor that leaves <c>required</c> members to its caller.</summary>
    public static MemberObstacle RequiredMembers { get; } = new(MemberObstacleKind.CannotBeCreated, 7, "it has 'required' members");

    public static MemberObstacle MultidimensionalArray { get; } = CannotBeUsed(8, "it uses an array with more than one dimension");

    /// <summary>A <c>static abstract</c> or <c>static virtual</c> member of an interface.</summary>
    public static MemberObstacle StaticVirtual { get; } = CannotBeUsed(9, "it can only be called through a type parameter");

    public static MemberObstacle Pointer { get; } = CannotBeUsed(10, "it uses a pointer");

    public static MemberObstacle FunctionPointer { get; } = CannotBeUsed(11, "it uses a function pointer");

    public static MemberObstacle ArgList { get; } = CannotBeUsed(12, "it uses '__arglist'");

    public static MemberObstacle UnknownFeature { get; } = CannotBeUsed(13, "it uses a modifier or feature that this compiler does not know");

    /// <summary>A type of an assembly that is not referenced.</summary>
    public static MemberObstacle MissingReference(string type, string assembly)
        => new(MemberObstacleKind.NeedsReference, 14, type, assembly);

    /// <summary>A type that the referenced version of its assembly does not have.</summary>
    public static MemberObstacle MissingFromReference(string type, string assembly)
        => new(MemberObstacleKind.NeedsOtherVersion, 14, type, assembly);

    /// <summary>Gets the obstacle of a member that has both.</summary>
    public static MemberObstacle? Worst(MemberObstacle? first, MemberObstacle? second)
        => second is null || first?.Rank >= second.Rank ? first : second;

    private static MemberObstacle Needs(int rank, string feature) => new(MemberObstacleKind.NeedsFeature, rank, feature);

    private static MemberObstacle CannotBeUsed(int rank, string reason) => new(MemberObstacleKind.CannotBeUsed, rank, reason);
}

/// <summary>The kinds of <see cref="MemberObstacle"/>. Each is reported by an error of its own.</summary>
internal enum MemberObstacleKind
{
    /// <summary>The compiler does not support a feature that the member needs.</summary>
    NeedsFeature,

    /// <summary>Silk has no form for something in the member's signature.</summary>
    CannotBeUsed,

    /// <summary>The member is a constructor, and the type cannot be created with it.</summary>
    CannotBeCreated,

    /// <summary>The member needs a type of an assembly that is not referenced.</summary>
    NeedsReference,

    /// <summary>The member needs a type that the referenced version of its assembly lacks.</summary>
    NeedsOtherVersion,
}
