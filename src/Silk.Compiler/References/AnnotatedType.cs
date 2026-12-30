using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type in the signature of a .NET member with what the annotations of the member say about null.
/// </summary>
/// <param name="WithoutNull">
/// The type without the <c>?</c> that comes from an annotation. A <c>Nullable</c> of a value type keeps its own.
/// </param>
/// <param name="Nullability">
/// What the annotations say about the value itself, <see cref="ValueNullability.NotNull"/> for a value type.
/// </param>
/// <param name="Parts">The element type of an array, or the type arguments of a constructed type.</param>
internal sealed record AnnotatedType(TypeSymbol WithoutNull, ValueNullability Nullability, ImmutableArray<AnnotatedType> Parts, SignatureType Signature)
{
    /// <summary>
    /// Gets the Silk type, with a <c>?</c> if the value may be null. A type that Silk does not have never gets one.
    /// </summary>
    public TypeSymbol Type
        => Nullability == ValueNullability.Nullable && WithoutNull.HasValue && WithoutNull != SignatureType.Unrepresentable
            ? new NullableTypeSymbol(WithoutNull)
            : WithoutNull;

    /// <summary>Gets whether the value may be null only because nothing is said about that.</summary>
    public bool IsUnannotated { get => field && Nullability == ValueNullability.Nullable && !IsRefined; init; }

    /// <summary>
    /// Gets whether <see cref="Nullability"/> comes from an attribute such as <c>[NotNull]</c>, so that it also holds
    /// for a reference type that a type parameter stands for.
    /// </summary>
    public bool IsRefined { get; init; }

    /// <summary>Gets what the type itself says about null, whatever such an attribute says.</summary>
    public ValueNullability Declared { get; init; } = Nullability;

    /// <summary>
    /// Gets whether <c>[AllowNull]</c> says that a <c>ref</c> parameter takes a variable that is null.
    /// </summary>
    public bool TakesNull { get; init; }

    /// <summary>
    /// Fills in what the type arguments of the declaring type say about null. A type parameter may be null unless both
    /// it and its argument say that it is not.
    /// </summary>
    /// <param name="typeArguments">The type arguments, or none if they are not known.</param>
    public AnnotatedType WithNullsOf(ImmutableArray<AnnotatedType> typeArguments)
    {
        if (typeArguments.IsEmpty)
            return this;
        if (Signature.TypeParameter is not { } position)
            return this with { Parts = [.. Parts.Select(part => part.WithNullsOf(typeArguments))] };

        var argument = typeArguments[position];
        if (argument.Signature.IsValueType)
            return argument;

        var declared = Declared == ValueNullability.Nullable || argument.Nullability == ValueNullability.Nullable ? ValueNullability.Nullable : ValueNullability.NotNull;
        return argument with
        {
            IsRefined = IsRefined,
            IsUnannotated = !HasNullAnnotation(this) && !HasNullAnnotation(argument),
            TakesNull = TakesNull,
            Declared = declared,
            Nullability = IsRefined ? Nullability : declared,
        };

        static bool HasNullAnnotation(AnnotatedType type) => type.Nullability == ValueNullability.Nullable && !type.IsUnannotated;
    }

    /// <summary>
    /// Gets whether two array types that are the same for the runtime disagree about null for their elements, at any
    /// depth, so that neither converts to the other.
    /// </summary>
    public bool DiffersInElements(AnnotatedType other)
        => ElementOf(this) is { } element
            && ElementOf(other) is { } otherElement
            && (OnlyFirstMayBeNull(element, otherElement) || OnlyFirstMayBeNull(otherElement, element) || element.DiffersInElements(otherElement));

    /// <summary>
    /// Gets whether a <c>ref</c> or <c>out</c> parameter of this type in a class does not fit the one in an interface.
    /// It may leave a null that the interface rules out, or a <c>ref</c> one refuses a null that is allowed there.
    /// </summary>
    public bool DiffersAsVariable(AnnotatedType expected, bool isRef)
        => OnlyFirstMayBeNull(Nullability, expected.Nullability)
            || isRef && !TakesNull && Nullability != ValueNullability.Nullable && OnlyFirstMayBeNull(expected.Declared, Declared);

    /// <summary>
    /// Gets whether a setter that takes this type in a class refuses a null that the one in an interface takes.
    /// </summary>
    public bool TakesFewerNulls(AnnotatedType expected)
        => OnlyFirstMayBeNull(expected.Nullability, Nullability);

    private static bool OnlyFirstMayBeNull(ValueNullability first, ValueNullability second)
        => first == ValueNullability.Nullable && second == ValueNullability.NotNull;

    private static AnnotatedType? ElementOf(AnnotatedType type) => type is { Signature: { ElementType: not null, IsValueType: false }, Parts: [var element] } ? element : null;

    // A type parameter without '?' can stand for a type with one, and one with '?' for a value type, which then has
    // none.
    private static bool OnlyFirstMayBeNull(AnnotatedType first, AnnotatedType second)
        => OnlyFirstMayBeNull(first.Nullability, second.Nullability)
            && !second.Signature.IsValueType
            && second.WithoutNull != TypeSymbol.Error;
}
