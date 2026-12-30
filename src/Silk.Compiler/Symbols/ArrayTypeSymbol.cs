namespace Silk.Compiler.Symbols;

/// <summary>A one-dimensional .NET array, such as the <c>string[]</c> that <c>String.Concat</c> takes.</summary>
internal sealed class ArrayTypeSymbol(TypeSymbol elementType, ElementNullability elementNullability = ElementNullability.NotNull) : TypeSymbol
{
    /// <summary>Gets the type of the elements, without <c>?</c>.</summary>
    public TypeSymbol ElementType { get; } = elementType;

    /// <summary>
    /// Gets the type of a value read from the array or stored in it, with <c>?</c> if an element may be null.
    /// </summary>
    public TypeSymbol ElementValueType => ElementNullability != ElementNullability.NotNull ? new NullableTypeSymbol(ElementType) : ElementType;

    public ElementNullability ElementNullability { get; } = elementNullability;

    /// <summary>
    /// Gets the type that a value converts to when it is passed or assigned to something of .NET with this type. If
    /// this type allows null elements, that one takes an array without nulls too.
    /// </summary>
    public ArrayTypeSymbol ForArgument => new(
        ElementType is ArrayTypeSymbol element ? element.ForArgument : ElementType,
        ElementNullability == ElementNullability.Nullable ? ElementNullability.NullableForArgument : ElementNullability);

    /// <summary>Gets the type that all arrays have in common that are the same for the runtime.</summary>
    public ArrayTypeSymbol WithoutNullability => new(ElementType is ArrayTypeSymbol element ? element.WithoutNullability : ElementType);

    public override string Name => NameOf(ElementType.Name);

    /// <summary>Gets the name of this array if the type of its elements has another name, such as a full one.</summary>
    public string NameOf(string elementType) => $"Array<{elementType}{(ElementNullability == ElementNullability.NotNull ? "" : "?")}>";

    public override bool Equals(TypeSymbol? other)
        => other is ArrayTypeSymbol array && ElementType == array.ElementType && ElementNullability == array.ElementNullability;

    /// <summary>
    /// Gets whether the other type converts to this one: they are the same, or this is the type for an argument.
    /// </summary>
    public bool Accepts(ArrayTypeSymbol other)
        => (ElementNullability == other.ElementNullability || ElementNullability == ElementNullability.NullableForArgument)
            && (ElementType == other.ElementType
                || ElementType is ArrayTypeSymbol element && other.ElementType is ArrayTypeSymbol otherElement && element.Accepts(otherElement));

    public override int GetHashCode() => HashCode.Combine(nameof(ArrayTypeSymbol), ElementType, ElementNullability);
}
