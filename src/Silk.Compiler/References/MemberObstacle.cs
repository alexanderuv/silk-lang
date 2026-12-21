namespace Silk.Compiler.References;

/// <summary>
/// Why a program cannot use a .NET member: it needs a feature the compiler does not have yet,
/// its signature has something Silk has no form for (rule 10.4.3), or it has a type that the
/// references do not have. Such a member is never a candidate in a call.
/// </summary>
/// <param name="Kind">What kind of obstacle it is, and so which error reports it.</param>
/// <param name="Rank">
/// How far the member is from being usable. Of several obstacles, a member has the one with the
/// highest rank, and of several members, an error is about the one with the lowest.
/// </param>
/// <param name="Text">
/// The missing feature, the reason the member cannot be used or the type cannot be created, or
/// the full name of the missing type.
/// </param>
/// <param name="Assembly">The assembly of the missing type, or <see langword="null"/>.</param>
internal sealed record MemberObstacle(MemberObstacleKind Kind, int Rank, string Text, string? Assembly = null)
{
    /// <summary>A C# <c>params</c> parameter, a <c>vararg</c> one in Silk (rule 10.4.1).</summary>
    public static MemberObstacle SeparateParamsArguments { get; } = Needs(0, "separate arguments for 'params'");

    /// <summary>Parameters a call leaves out, which take their defaults from metadata.</summary>
    public static MemberObstacle OmittedArguments { get; } = Needs(1, "default values for omitted arguments");

    /// <summary>A <c>ref</c>, <c>out</c>, <c>in</c> or <c>ref readonly</c> parameter.</summary>
    public static MemberObstacle ByReferenceArguments { get; } = Needs(2, "arguments passed by reference");

    /// <summary>A delegate type, for which a program would pass a function.</summary>
    public static MemberObstacle Delegates { get; } = Needs(3, "delegates");

    /// <summary>An event.</summary>
    public static MemberObstacle Events { get; } = Needs(4, "events");

    /// <summary>A property that takes arguments, such as a C# indexer.</summary>
    public static MemberObstacle Indexers { get; } = Needs(5, "indexers");

    /// <summary><c>IntPtr</c> or <c>UIntPtr</c>.</summary>
    public static MemberObstacle NativeIntegers { get; } = Needs(6, "native-sized integers");

    /// <summary>A generic type other than those with an obstacle of their own.</summary>
    public static MemberObstacle GenericTypes { get; } = Needs(7, "generic types");

    /// <summary>A method with type parameters.</summary>
    public static MemberObstacle GenericMethods { get; } = Needs(8, "generic methods");

    /// <summary>A nullable value type.</summary>
    public static MemberObstacle NullableValues { get; } = Needs(9, "Nullable<T>");

    /// <summary>A method that returns a reference to a variable.</summary>
    public static MemberObstacle RefReturns { get; } = Needs(10, "'ref' returns");

    /// <summary>A <c>ref struct</c>, such as a span.</summary>
    public static MemberObstacle RefStructs { get; } = Needs(11, "'ref struct' types");

    /// <summary>A constructor that leaves <c>required</c> members to its caller.</summary>
    public static MemberObstacle RequiredMembers { get; } = new(MemberObstacleKind.CannotBeCreated, 12, "it has 'required' members");

    /// <summary>An array with several dimensions.</summary>
    public static MemberObstacle MultidimensionalArray { get; } = CannotBeUsed(13, "it uses an array with more than one dimension");

    /// <summary>A <c>static abstract</c> or <c>static virtual</c> member of an interface.</summary>
    public static MemberObstacle StaticVirtual { get; } = CannotBeUsed(14, "it can only be called through a type parameter");

    /// <summary>A pointer.</summary>
    public static MemberObstacle Pointer { get; } = CannotBeUsed(15, "it uses a pointer");

    /// <summary>A function pointer.</summary>
    public static MemberObstacle FunctionPointer { get; } = CannotBeUsed(16, "it uses a function pointer");

    /// <summary>Arguments of any number and type, without a parameter.</summary>
    public static MemberObstacle ArgList { get; } = CannotBeUsed(17, "it uses '__arglist'");

    /// <summary>A required modifier or compiler feature that this compiler does not know.</summary>
    public static MemberObstacle UnknownFeature { get; } = CannotBeUsed(18, "it uses a modifier or feature that this compiler does not know");

    /// <summary>
    /// A type of an assembly that is not referenced.
    /// </summary>
    /// <param name="type">The full name of the type.</param>
    /// <param name="assembly">The name of the assembly metadata expects it in.</param>
    public static MemberObstacle MissingReference(string type, string assembly)
        => new(MemberObstacleKind.NeedsReference, 19, type, assembly);

    /// <summary>
    /// A type that the referenced version of its assembly does not have.
    /// </summary>
    /// <param name="type">The full name of the type.</param>
    /// <param name="assembly">The name of the assembly.</param>
    public static MemberObstacle MissingFromReference(string type, string assembly)
        => new(MemberObstacleKind.NeedsOtherVersion, 19, type, assembly);

    /// <summary>
    /// Gets the obstacle of a member that has both <paramref name="first"/> and <paramref name="second"/>.
    /// </summary>
    public static MemberObstacle? Worst(MemberObstacle? first, MemberObstacle? second)
        => second is null || first?.Rank >= second.Rank ? first : second;

    private static MemberObstacle Needs(int rank, string feature) => new(MemberObstacleKind.NeedsFeature, rank, feature);

    private static MemberObstacle CannotBeUsed(int rank, string reason) => new(MemberObstacleKind.CannotBeUsed, rank, reason);
}

/// <summary>
/// The kinds of <see cref="MemberObstacle"/>.
/// </summary>
internal enum MemberObstacleKind
{
    /// <summary>The compiler does not support a feature the member needs yet.</summary>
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
