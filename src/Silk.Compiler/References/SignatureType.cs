using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type in the signature of a .NET member, with what keeps a program from using a member that has it.
/// </summary>
/// <param name="Type">
/// The Silk type. For a type with an obstacle, it is what the type accepts from an argument, as
/// far as Silk can tell: the referred type for a by-reference type, <see cref="TypeSymbol.Error"/>, which accepts anything, for a type
/// parameter, and <see cref="Unrepresentable"/> for anything else.
/// </param>
/// <param name="Obstacle">Why no program can use the type, or <see langword="null"/> if it can.</param>
/// <param name="ElementType">The element type of an array or a <c>ReadOnlySpan</c>, otherwise <see langword="null"/>.</param>
/// <param name="TypeArguments">
/// The type arguments of a constructed type, the element type of an array of several dimensions, the type that a pointer points
/// to, and what a function pointer returns and takes.
/// </param>
/// <param name="IsValueType">Whether it is a value type, which <see cref="Type"/> does not say for a type with an obstacle.</param>
/// <param name="HasAnnotation">
/// Whether the metadata has an annotation for the type itself: one of a reference type, a type parameter, a pointer or a
/// constructed value type other than <c>Nullable</c> has one (runtime semantics 10.4).
/// </param>
/// <param name="IsByReference">
/// Whether this is a reference to a variable of the type, which a parameter may be, but not yet a return type.
/// </param>
/// <param name="IsExternalInit">Whether it has the modifier that marks the return type of a C# <c>init</c> setter.</param>
/// <param name="IsVolatile">Whether it has the modifier that marks the type of a <c>volatile</c> field.</param>
/// <param name="TypeParameter">
/// The position of the type parameter that this is among those of the declaring type, otherwise <see langword="null"/>.
/// </param>
internal sealed record SignatureType(
    TypeSymbol Type,
    MemberObstacle? Obstacle = null,
    SignatureType? ElementType = null,
    ImmutableArray<SignatureType> TypeArguments = default,
    bool IsValueType = false,
    bool HasAnnotation = true,
    bool IsByReference = false,
    bool IsExternalInit = false,
    bool IsVolatile = false,
    int? TypeParameter = null)
{
    /// <summary>
    /// Gets the type that stands for every type that no value in a Silk program can have. No
    /// type converts to it.
    /// </summary>
    public static NamedTypeSymbol Unrepresentable { get; } = new("", "?");

    /// <summary>
    /// Creates a type that no value can have, because of <paramref name="obstacle"/>.
    /// </summary>
    public static SignatureType Without(MemberObstacle obstacle) => new(Unrepresentable, obstacle);
}
