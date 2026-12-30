namespace Silk.Compiler.Symbols;

/// <summary>
/// A nullable type <c>T?</c>. The underlying type is never itself nullable, and two with the same one are equal.
/// </summary>
internal sealed class NullableTypeSymbol : TypeSymbol
{
    public NullableTypeSymbol(TypeSymbol underlyingType)
    {
        if (underlyingType is NullableTypeSymbol)
            throw new ArgumentException($"'{underlyingType.Name}' is already nullable.", nameof(underlyingType));

        UnderlyingType = underlyingType;
    }

    /// <summary>Gets <c>T?</c>, or <paramref name="type"/> itself if it is nullable or has no values.</summary>
    public static TypeSymbol MadeNullable(TypeSymbol type)
        => type is NullableTypeSymbol || !type.HasValue ? type : new NullableTypeSymbol(type);

    public TypeSymbol UnderlyingType { get; }

    public override string Name => NameOf(UnderlyingType.Name);

    /// <summary>
    /// Gets the name of this type if the underlying one has another name, such as a full one. The parentheses tell
    /// <c>((Int) -&gt; Bool)?</c> apart from <c>(Int) -&gt; Bool?</c>.
    /// </summary>
    public string NameOf(string underlyingType) => UnderlyingType is FunctionTypeSymbol ? $"({underlyingType})?" : $"{underlyingType}?";

    public override bool IsValueType => UnderlyingType.IsValueType;

    public override ToStringConversion ToStringConversion => UnderlyingType.ToStringConversion;

    public override bool Equals(TypeSymbol? other)
        => other is NullableTypeSymbol nullable && UnderlyingType == nullable.UnderlyingType;

    public override int GetHashCode() => HashCode.Combine(UnderlyingType, nameof(NullableTypeSymbol));
}
