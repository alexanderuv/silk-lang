namespace Silk.Compiler.Symbols;

/// <summary>
/// A one-dimensional .NET array, such as the <c>string[]</c> that <c>String.Concat</c> takes.
/// It cannot yet be written in Silk.
/// </summary>
/// <param name="elementType">The type of the elements, without <c>?</c>.</param>
/// <param name="elementMayBeNull">Whether .NET says that an element may be null, as for a C# <c>string?[]</c>.</param>
internal sealed class ArrayTypeSymbol(TypeSymbol elementType, bool elementMayBeNull = false) : TypeSymbol
{
    /// <summary>
    /// Gets the type of the elements, or of those that are not null if <see cref="ElementMayBeNull"/>.
    /// </summary>
    public TypeSymbol ElementType { get; } = elementType;

    /// <summary>
    /// Gets whether .NET says that an element may be null.
    /// </summary>
    public bool ElementMayBeNull { get; } = elementMayBeNull;

    /// <inheritdoc/>
    public override string Name => $"Array<{ElementType.Name}{(ElementMayBeNull ? "?" : "")}>";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is ArrayTypeSymbol array && ElementType == array.ElementType && ElementMayBeNull == array.ElementMayBeNull;

    /// <summary>
    /// Gets whether this is the type of <paramref name="other"/> apart from places in which this
    /// one allows null and <paramref name="other"/> does not.
    /// </summary>
    public bool Accepts(ArrayTypeSymbol other)
        => (ElementMayBeNull || !other.ElementMayBeNull)
            && (ElementType == other.ElementType
                || ElementType is ArrayTypeSymbol element && other.ElementType is ArrayTypeSymbol otherElement && element.Accepts(otherElement));

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(nameof(ArrayTypeSymbol), ElementType, ElementMayBeNull);
}
