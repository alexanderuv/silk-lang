namespace Silk.Compiler.Symbols;

/// <summary>
/// A nullable type <c>T?</c>: the values of <see cref="UnderlyingType"/> and <c>null</c>.
/// </summary>
/// <remarks>
/// Nullable types are equal when their underlying types are. The underlying type is
/// never itself nullable: <c>T??</c> holds the same values as <c>T?</c>, so it has no
/// type of its own.
/// </remarks>
internal sealed class NullableTypeSymbol : TypeSymbol
{
    /// <summary>
    /// Creates the nullable form of <paramref name="underlyingType"/>, which must not be nullable.
    /// </summary>
    public NullableTypeSymbol(TypeSymbol underlyingType)
    {
        if (underlyingType is NullableTypeSymbol)
            throw new ArgumentException($"'{underlyingType.Name}' is already nullable.", nameof(underlyingType));

        UnderlyingType = underlyingType;
    }

    /// <summary>
    /// Gets the type whose values, together with <c>null</c>, this type holds.
    /// </summary>
    public TypeSymbol UnderlyingType { get; }

    /// <inheritdoc/>
    public override string Name => $"{UnderlyingType.Name}?";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is NullableTypeSymbol nullable && UnderlyingType == nullable.UnderlyingType;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(typeof(NullableTypeSymbol), UnderlyingType);
}
