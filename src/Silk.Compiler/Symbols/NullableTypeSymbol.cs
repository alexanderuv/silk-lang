namespace Silk.Compiler.Symbols;

/// <summary>
/// A nullable type <c>T?</c>: the values of <see cref="UnderlyingType"/> and <c>null</c>.
/// </summary>
/// <remarks>
/// Nullable types are equal when their underlying types are.
/// </remarks>
internal sealed class NullableTypeSymbol(TypeSymbol underlyingType) : TypeSymbol
{
    /// <summary>
    /// Gets the type whose values, together with <c>null</c>, this type holds.
    /// </summary>
    public TypeSymbol UnderlyingType { get; } = underlyingType;

    /// <inheritdoc/>
    public override string Name => $"{UnderlyingType.Name}?";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is NullableTypeSymbol nullable && UnderlyingType == nullable.UnderlyingType;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(typeof(NullableTypeSymbol), UnderlyingType);
}
