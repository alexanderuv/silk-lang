using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type in the signature of a .NET member with what the annotations of the member say about null (rule 10.1).
/// </summary>
/// <param name="Unannotated">
/// The type without the <c>?</c> that comes from an annotation. A <c>Nullable</c> of a value type has its own.
/// </param>
/// <param name="Nullability">What the annotations say about the value itself, <see cref="ValueNullability.NotNull"/> for a value type.</param>
/// <param name="Parts">The element type of an array, or the type arguments of a constructed type.</param>
/// <param name="Signature">The type as the signature has it, without annotations.</param>
internal sealed record AnnotatedType(TypeSymbol Unannotated, ValueNullability Nullability, ImmutableArray<AnnotatedType> Parts, SignatureType Signature)
{
    /// <summary>
    /// Gets the Silk type: <c>T?</c> if the value may be null, and <c>T</c> if it may not or nothing is said about it. A type
    /// that Silk does not have stays as it is.
    /// </summary>
    public TypeSymbol Type
        => Nullability == ValueNullability.Nullable && Unannotated.HasValue && Unannotated != SignatureType.Unrepresentable
            ? new NullableTypeSymbol(Unannotated)
            : Unannotated;

    /// <summary>
    /// Gets whether <see cref="Nullability"/> comes from an attribute such as <c>[NotNull]</c>, so that it also holds for a
    /// reference type that a type parameter stands for (rule 10.1.1).
    /// </summary>
    public bool IsRefined { get; init; }

    /// <summary>
    /// Gets what the type itself says about the value, which such an attribute does not change.
    /// </summary>
    public ValueNullability Declared { get; init; } = Nullability;

    /// <summary>
    /// Fills in what the type arguments of the declaring type say about null: a type parameter stands for its argument, which
    /// may be null if either has a <c>?</c>. Of a type that only contains type parameters, just the <see cref="Parts"/> change.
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

        var declared = Declared == ValueNullability.Nullable || argument.Nullability == ValueNullability.Nullable ? ValueNullability.Nullable
            : Declared == ValueNullability.Unannotated ? ValueNullability.Unannotated
            : argument.Nullability;
        return argument with { IsRefined = IsRefined, Declared = declared, Nullability = IsRefined ? Nullability : declared };
    }

    /// <summary>
    /// Gets whether this and <paramref name="other"/>, the same type for the runtime, are arrays, or arrays of arrays, of which
    /// only one says that an element may be null, so that neither converts to the other (rules 8.5 and 10.1.4).
    /// </summary>
    public bool DiffersInElements(AnnotatedType other)
        => ElementOf(this) is { } element
            && ElementOf(other) is { } otherElement
            && (OnlyFirstMayBeNull(element, otherElement) || OnlyFirstMayBeNull(otherElement, element) || element.DiffersInElements(otherElement));

    /// <summary>
    /// Gets whether this, the type of a <c>ref</c> or <c>out</c> parameter in a class, does not fit <paramref name="expected"/>,
    /// the one in an interface: the variable may be null after a call where the interface says that it is not, or it is a
    /// <c>ref</c> one of another type.
    /// </summary>
    public bool DiffersAsVariable(AnnotatedType expected, bool isRef)
        => IsComparable(expected)
            && (OnlyFirstMayBeNull(Nullability, expected.Nullability)
                || isRef && Nullability != ValueNullability.Nullable && OnlyFirstMayBeNull(expected.Declared, Declared));

    /// <summary>
    /// Gets whether this, the type that the setter of a property takes in a class, does not fit <paramref name="expected"/>, the
    /// one in an interface, because that takes a null which would become the value of a property that is never null. A setter
    /// with <c>[AllowNull]</c> takes one without that.
    /// </summary>
    public bool DiffersAsAssigned(AnnotatedType expected)
        => IsComparable(expected)
            && OnlyFirstMayBeNull(expected.Nullability, Nullability)
            && Declared == ValueNullability.NotNull;

    // Both are the same type for the runtime. No program can use a member with one that Silk does not have, and a type parameter
    // says nothing without its argument.
    private bool IsComparable(AnnotatedType expected)
        => Signature.TypeParameter is null
            && expected is { Signature.IsValueType: false, Unannotated.HasValue: true }
            && expected.Unannotated != SignatureType.Unrepresentable;

    private static bool OnlyFirstMayBeNull(ValueNullability first, ValueNullability second)
        => first == ValueNullability.Nullable && second == ValueNullability.NotNull;

    private static AnnotatedType? ElementOf(AnnotatedType type) => type is { Signature: { ElementType: not null, IsValueType: false }, Parts: [var element] } ? element : null;

    // A type parameter without '?' can stand for a type with one, and one with '?' for a value type, which has none then.
    private static bool OnlyFirstMayBeNull(AnnotatedType first, AnnotatedType second)
        => OnlyFirstMayBeNull(first.Nullability, second.Nullability)
            && !second.Signature.IsValueType
            && second.Unannotated != TypeSymbol.Error;
}
