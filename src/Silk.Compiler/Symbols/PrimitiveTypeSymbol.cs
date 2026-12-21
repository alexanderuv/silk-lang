namespace Silk.Compiler.Symbols;

/// <summary>
/// A type built into the language, identified by its <see cref="SpecialType"/>. There
/// is one instance per primitive (see <see cref="TypeSymbol.FromSpecialType"/>), so it
/// is equal only to itself.
/// </summary>
/// <remarks>
/// The primitives are the single source of truth for everything the compiler needs to
/// know about them: the names they are registered under, their numeric classification,
/// and how they convert to text. Adding a primitive type means adding a
/// <see cref="Symbols.SpecialType"/> and an entry on <see cref="TypeSymbol"/> (plus binder
/// rules for its literals and operators, and its metadata encoding).
/// </remarks>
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

    /// <summary>
    /// Gets which primitive type this is.
    /// </summary>
    public SpecialType SpecialType { get; }

    /// <inheritdoc/>
    public override string Name => SpecialType.ToString();

    /// <summary>
    /// Gets the alternative names this type is also registered under (e.g. <c>Int32</c> for <c>Int</c>).
    /// </summary>
    public IReadOnlyList<string> Aliases { get; }

    /// <inheritdoc/>
    public override ToStringConversion ToStringConversion { get; }

    /// <inheritdoc/>
    public override NumericKind NumericKind { get; }

    /// <inheritdoc/>
    public override int BitWidth { get; }

    /// <inheritdoc/>
    public override bool HasValue => SpecialType is not (SpecialType.Unit or SpecialType.Nothing);

    /// <inheritdoc/>
    public override bool IsValueType => HasValue && SpecialType is not (SpecialType.Any or SpecialType.String);

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => (int)SpecialType;
}
