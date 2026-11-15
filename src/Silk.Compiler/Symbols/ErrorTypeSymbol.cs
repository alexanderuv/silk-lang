using System.Runtime.CompilerServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of an expression that failed to bind. It stands in for any type during
/// error recovery, so one error is not reported again as a type mismatch. Its one
/// instance is <see cref="TypeSymbol.Error"/>.
/// </summary>
internal sealed class ErrorTypeSymbol : TypeSymbol
{
    internal ErrorTypeSymbol()
    {
    }

    /// <inheritdoc/>
    public override string Name => "?";

    /// <inheritdoc/>
    public override bool HasValue => false;

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}
