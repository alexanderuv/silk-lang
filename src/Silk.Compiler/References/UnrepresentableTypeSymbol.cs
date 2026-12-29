using System.Runtime.CompilerServices;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The type that stands in a signature for every one that no value in a Silk program can have (see
/// <see cref="SignatureType.Unrepresentable"/>). Nobody declares it, so it is no <see cref="NamedTypeSymbol"/>.
/// </summary>
internal sealed class UnrepresentableTypeSymbol : TypeSymbol
{
    /// <inheritdoc/>
    public override string Name => "?";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
