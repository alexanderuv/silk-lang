using System.Runtime.CompilerServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of an expression that failed to bind. It matches any type, so that an error is not reported again as a type
/// mismatch.
/// </summary>
internal sealed class ErrorTypeSymbol : TypeSymbol
{
    internal ErrorTypeSymbol()
    {
    }

    public override string Name => "?";

    public override bool HasValue => false;

    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
