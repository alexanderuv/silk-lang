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
internal sealed record AnnotatedType(TypeSymbol Unannotated, ValueNullability Nullability, ImmutableArray<AnnotatedType> Parts)
{
    /// <summary>
    /// Gets the Silk type: <c>T?</c> if the value may be null, and <c>T</c> if it may not or nothing is said about it. A type
    /// that Silk does not have stays as it is.
    /// </summary>
    public TypeSymbol Type
        => Nullability == ValueNullability.Nullable && Unannotated.HasValue && Unannotated != SignatureType.Unrepresentable
            ? new NullableTypeSymbol(Unannotated)
            : Unannotated;
}
