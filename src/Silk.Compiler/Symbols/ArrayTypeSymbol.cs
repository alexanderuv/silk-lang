namespace Silk.Compiler.Symbols;

/// <summary>
/// A one-dimensional .NET array, such as the <c>string[]</c> that <c>String.Concat</c> takes.
/// It cannot yet be written in Silk.
/// </summary>
/// <param name="elementType">The type of the elements.</param>
internal sealed class ArrayTypeSymbol(TypeSymbol elementType) : TypeSymbol
{
    /// <summary>
    /// Gets the type of the elements.
    /// </summary>
    public TypeSymbol ElementType { get; } = elementType;

    /// <inheritdoc/>
    public override string Name => $"Array<{ElementType.Name}>";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other) => other is ArrayTypeSymbol array && ElementType == array.ElementType;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(nameof(ArrayTypeSymbol), ElementType);
}
