using System.Runtime.CompilerServices;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>The type of <see cref="SignatureType.Unrepresentable"/>.</summary>
internal sealed class UnrepresentableTypeSymbol : TypeSymbol
{
    public override string Name => "?";

    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
