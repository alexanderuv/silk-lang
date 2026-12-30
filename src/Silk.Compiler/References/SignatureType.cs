using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type in the signature of a .NET member, with what keeps a program from using a member that has it.
/// </summary>
/// <param name="Type">
/// The Silk type, if there is one. Otherwise it is <see cref="TypeSymbol.Error"/>, which accepts any argument, for a
/// type parameter, and <see cref="Unrepresentable"/>, which accepts none, for any other type.
/// </param>
/// <param name="Obstacle">Why no program can use the type, or <see langword="null"/> if it can.</param>
/// <param name="ElementType">The element type of an array or a <c>ReadOnlySpan</c>.</param>
/// <param name="TypeArguments">
/// The type arguments of a constructed type. An array of several dimensions, a pointer and a function pointer have the
/// types that they contain here.
/// </param>
/// <param name="IsValueType">
/// Whether it is a value type, which <see cref="Type"/> does not say for a type with an obstacle.
/// </param>
/// <param name="HasAnnotation">
/// Whether metadata has an annotation about null for the type itself. A pointer and a constructed value type have one
/// too, except <c>Nullable</c>.
/// </param>
/// <param name="IsByReference">Whether this is a reference to a variable of the type.</param>
/// <param name="IsExternalInit">Whether it is marked as the return type of a C# <c>init</c> setter.</param>
/// <param name="IsVolatile">Whether it is marked as the type of a <c>volatile</c> field.</param>
/// <param name="TypeParameter">The position of the type parameter of the declaring type that this is, if any.</param>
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
    /// Gets the type that stands for every type that no value in a Silk program can have. No type converts to it.
    /// </summary>
    public static TypeSymbol Unrepresentable { get; } = new UnrepresentableTypeSymbol();

    /// <summary>Creates a type that no value can have, because of the obstacle.</summary>
    public static SignatureType Without(MemberObstacle obstacle) => new(Unrepresentable, obstacle);
}
