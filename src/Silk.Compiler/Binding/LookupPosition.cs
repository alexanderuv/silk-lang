namespace Silk.Compiler.Binding;

/// <summary>
/// Where a name is found: the level, and for <see cref="LookupLevel.Inherited"/> how far out the class
/// is that has it.
/// </summary>
internal readonly record struct LookupPosition(LookupLevel Level, int Depth = 0) : IComparable<LookupPosition>
{
    /// <inheritdoc/>
    public int CompareTo(LookupPosition other) => (Level, Depth).CompareTo((other.Level, other.Depth));
}
