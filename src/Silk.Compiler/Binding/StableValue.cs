using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A value that is the same wherever it is read, so that what a test proves about it stays true (rule 7.12): that of a
/// variable, <c>self</c>, or a stored property of another such value. Two reads are of the same value if these are equal.
/// </summary>
/// <param name="Symbol">The variable or property, or <see langword="null"/> for <c>self</c>.</param>
/// <param name="Owner">What the property belongs to, or <see langword="null"/> for a variable, <c>self</c> or a property at the top level.</param>
internal sealed record StableValue(ValueSymbol? Symbol, StableValue? Owner = null)
{
    /// <summary>
    /// The object or struct that a member is called on.
    /// </summary>
    public static readonly StableValue Self = new((ValueSymbol?)null);
}
