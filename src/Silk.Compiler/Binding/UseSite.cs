using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The use of a member, which decides together with the visibility of the member whether the code can use it.
/// </summary>
/// <param name="Scope">The scope of the code.</param>
/// <param name="Receiver">
/// The type of the object that the member is used on, or <see langword="null"/> if a subclass can use a
/// <c>protected</c> member whatever that is: on <c>super</c>, and where the member needs no object because it is
/// static or a type.
/// </param>
internal readonly record struct UseSite(Scope Scope, TypeSymbol? Receiver)
{
    /// <summary>Gets whether the member is used through a value, a type, or possibly either.</summary>
    public UsedThrough Through { get; private init; }

    /// <summary>Gets whether the use is through the type itself, so that it means no instance member.</summary>
    public bool IsThroughType => Through == UsedThrough.Type;

    /// <summary>
    /// Gets the use in <paramref name="scope"/> of a member of <paramref name="type"/>: through the type itself if
    /// <paramref name="isStatic"/>, and otherwise on a value of it.
    /// </summary>
    public static UseSite Of(NamedType type, bool isStatic, Scope scope)
        => new(scope, isStatic || type.IsSuper ? null : type.Type) { Through = isStatic ? UsedThrough.Type : UsedThrough.Value };

    /// <summary>
    /// Gets the use in <paramref name="scope"/> of a member of <paramref name="receiver"/>, or of a static one or one of
    /// the top level if that is <see langword="null"/>.
    /// </summary>
    public static UseSite Of(BoundExpression? receiver, Scope scope)
        => new(scope, receiver is BoundSelfExpression { SuperType: not null } ? null : receiver?.Type) { Through = receiver is null ? UsedThrough.Either : UsedThrough.Value };

    /// <summary>Gets the same use of a member that needs no object if <paramref name="isStatic"/>.</summary>
    public UseSite ForMember(bool isStatic) => isStatic ? this with { Receiver = null } : this;
}

internal enum UsedThrough
{
    /// <summary>Through a type or a value, as a name alone is, or where it is not known through which.</summary>
    Either,

    Value,

    Type,
}
