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

    /// <summary>Gets <c>T?</c>, or <paramref name="type"/> itself if it is nullable or has no values.</summary>
    public static TypeSymbol MadeNullable(TypeSymbol type)
        => type is NullableTypeSymbol || !type.HasValue ? type : new NullableTypeSymbol(type);

    /// <summary>
    /// Gets the type whose values, together with <c>null</c>, this type holds.
    /// </summary>
    public TypeSymbol UnderlyingType { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// A function type is parenthesized, so <c>((Int) -&gt; Bool)?</c> is told apart
    /// from <c>(Int) -&gt; Bool?</c>.
    /// </remarks>
    public override string Name => NameOf(UnderlyingType.Name);

    /// <summary>
    /// Gets the name of this type when that of its <see cref="UnderlyingType"/> is <paramref name="underlyingType"/>.
    /// </summary>
    public string NameOf(string underlyingType) => UnderlyingType is FunctionTypeSymbol ? $"({underlyingType})?" : $"{underlyingType}?";

    /// <inheritdoc/>
    public override bool IsValueType => UnderlyingType.IsValueType;

    /// <inheritdoc/>
    public override ToStringConversion ToStringConversion => UnderlyingType.ToStringConversion;

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is NullableTypeSymbol nullable && UnderlyingType == nullable.UnderlyingType;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(UnderlyingType, nameof(NullableTypeSymbol));
}
