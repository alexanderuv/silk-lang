using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type in the signature of a .NET member, with what keeps a program from using a member that has it.
/// </summary>
/// <param name="Type">
/// The Silk type. For a type with an obstacle, it is what the type accepts from an argument, as
/// far as Silk can tell: the referred type for a by-reference type, <c>T</c> for
/// <c>Nullable&lt;T&gt;</c>, <see cref="TypeSymbol.Error"/>, which accepts anything, for a type
/// parameter, and <see cref="Unrepresentable"/> for anything else.
/// </param>
/// <param name="Obstacle">Why no program can use the type, or <see langword="null"/> if it can.</param>
/// <param name="ElementType">The element type of an array or a <c>ReadOnlySpan</c>, otherwise <see langword="null"/>.</param>
/// <param name="IsByReference">
/// Whether this is a reference to a variable of the type. It is an obstacle, but a different
/// one for a parameter and for a return type.
/// </param>
/// <param name="IsExternalInit">Whether it has the modifier that marks the return type of a C# <c>init</c> setter.</param>
/// <param name="IsVolatile">Whether it has the modifier that marks the type of a <c>volatile</c> field.</param>
internal readonly record struct SignatureType(
    TypeSymbol Type,
    MemberObstacle? Obstacle = null,
    TypeSymbol? ElementType = null,
    bool IsByReference = false,
    bool IsExternalInit = false,
    bool IsVolatile = false)
{
    /// <summary>
    /// Gets the type that stands for every type that no value in a Silk program can have. No
    /// type converts to it.
    /// </summary>
    public static NamedTypeSymbol Unrepresentable { get; } = new("", "?");

    /// <summary>
    /// Gets whether this is known to be the same type as <paramref name="other"/>, as far as the
    /// signature of a member goes. Types that Silk has no form for are not told apart, so they
    /// are never known to be the same.
    /// </summary>
    public bool IsSameAs(SignatureType other)
        => Type != Unrepresentable && Type != TypeSymbol.Error
            && Type == other.Type && Obstacle == other.Obstacle && IsByReference == other.IsByReference;

    /// <summary>
    /// Creates a type that no value can have, because of <paramref name="obstacle"/>.
    /// </summary>
    public static SignatureType Without(MemberObstacle obstacle) => new(Unrepresentable, obstacle);
}
