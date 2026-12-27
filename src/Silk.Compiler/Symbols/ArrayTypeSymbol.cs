namespace Silk.Compiler.Symbols;

/// <summary>
/// A one-dimensional .NET array, such as the <c>string[]</c> that <c>String.Concat</c> takes.
/// It cannot yet be written in Silk.
/// </summary>
/// <param name="elementType">The type of the elements, without <c>?</c>.</param>
/// <param name="elementNullability">What .NET says about null for the elements.</param>
internal sealed class ArrayTypeSymbol(TypeSymbol elementType, ElementNullability elementNullability = ElementNullability.NotNull) : TypeSymbol
{
    /// <summary>
    /// Gets the type of the elements, without <c>?</c> or <c>!</c>.
    /// </summary>
    public TypeSymbol ElementType { get; } = elementType;

    /// <summary>
    /// Gets the type of the values that are read from the array and stored in it: <see cref="ElementType"/>, with <c>?</c> if
    /// an element may be null.
    /// </summary>
    public TypeSymbol ElementValueType => ElementNullability is ElementNullability.Nullable or ElementNullability.NullableForArgument ? new NullableTypeSymbol(ElementType) : ElementType;

    /// <summary>
    /// Gets what .NET says about null for the elements.
    /// </summary>
    public ElementNullability ElementNullability { get; } = elementNullability;

    /// <summary>
    /// Gets the type that an argument for a .NET parameter of this type converts to: one that takes
    /// an array without nulls too where this one allows null (rule 10.1.4).
    /// </summary>
    public ArrayTypeSymbol ForArgument => new(
        ElementType is ArrayTypeSymbol element ? element.ForArgument : ElementType,
        ElementNullability == ElementNullability.Nullable ? ElementNullability.NullableForArgument : ElementNullability);

    /// <summary>
    /// Gets this type without what .NET says about null for the elements, the type that all arrays
    /// have in common that are the same for the runtime.
    /// </summary>
    public ArrayTypeSymbol WithoutNullability => new(ElementType is ArrayTypeSymbol element ? element.WithoutNullability : ElementType);

    /// <inheritdoc/>
    public override string Name => NameOf(ElementType.Name);

    /// <summary>
    /// Gets the name of this array when that of its elements' type is <paramref name="elementType"/>.
    /// </summary>
    public string NameOf(string elementType) => $"Array<{elementType}{ElementNullability switch
    {
        ElementNullability.Nullable or ElementNullability.NullableForArgument => "?",
        ElementNullability.Unannotated => "!",
        _ => "",
    }}>";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is ArrayTypeSymbol array && ElementType == array.ElementType && ElementNullability == array.ElementNullability;

    /// <summary>
    /// Gets whether <paramref name="other"/> converts to this type: they are the same apart from
    /// what an unannotated one of them does not say about null (rule 7.16.1), or this is the
    /// type for an argument (rule 10.1.4).
    /// </summary>
    public bool Accepts(ArrayTypeSymbol other)
        => (ElementNullability == other.ElementNullability
                || ElementNullability is ElementNullability.Unannotated or ElementNullability.NullableForArgument
                || other.ElementNullability == ElementNullability.Unannotated)
            && (ElementType == other.ElementType
                || ElementType is ArrayTypeSymbol element && other.ElementType is ArrayTypeSymbol otherElement && element.Accepts(otherElement));

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(nameof(ArrayTypeSymbol), ElementType, ElementNullability);
}
