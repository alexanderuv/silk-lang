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
    /// <summary>
    /// Gets whether the use is known to be through the type itself, so that it means no instance member. Without a
    /// <see cref="Receiver"/>, it can also be on <c>super</c>.
    /// </summary>
    public bool IsThroughType { get; private init; }

    /// <summary>
    /// Gets the use in <paramref name="scope"/> of a member of <paramref name="type"/>: through the type itself if
    /// <paramref name="isStatic"/>, and otherwise on a value of it.
    /// </summary>
    public static UseSite Of(NamedType type, bool isStatic, Scope scope) => new(scope, isStatic || type.IsSuper ? null : type.Type) { IsThroughType = isStatic };

    /// <summary>
    /// Gets the use in <paramref name="scope"/> of a member of <paramref name="receiver"/>, or of a static one or one of
    /// the top level if that is <see langword="null"/>.
    /// </summary>
    public static UseSite Of(BoundExpression? receiver, Scope scope)
        => new(scope, receiver is BoundSelfExpression { SuperType: not null } ? null : receiver?.Type);

    /// <summary>Gets the same use of a member that needs no object if <paramref name="isStatic"/>.</summary>
    public UseSite ForMember(bool isStatic) => isStatic ? this with { Receiver = null } : this;
}
