namespace Silk.Compiler.Symbols;

/// <summary>
/// A type built into the language. There is one instance for each <see cref="SpecialType"/>, so it is equal only to
/// itself.
/// </summary>
internal sealed class PrimitiveTypeSymbol : TypeSymbol
{
    internal PrimitiveTypeSymbol(
        SpecialType specialType,
        ToStringConversion toStringConversion,
        NumericKind numericKind,
        int bitWidth,
        params ReadOnlySpan<string> aliases)
    {
        SpecialType = specialType;
        ToStringConversion = toStringConversion;
        NumericKind = numericKind;
        BitWidth = bitWidth;
        Aliases = [.. aliases];
    }

    public SpecialType SpecialType { get; }

    public override string Name => SpecialType.ToString();

    /// <summary>Gets the other names of the type, such as <c>Int32</c> for <c>Int</c>.</summary>
    public IReadOnlyList<string> Aliases { get; }

    public override ToStringConversion ToStringConversion { get; }

    public override NumericKind NumericKind { get; }

    public override int BitWidth { get; }

    public override bool HasValue => SpecialType is not (SpecialType.Unit or SpecialType.Nothing);

    public override bool IsValueType => HasValue && SpecialType is not (SpecialType.Any or SpecialType.String);

    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => (int)SpecialType;
}
