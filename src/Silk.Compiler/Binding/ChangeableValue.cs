using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A value that another read may find changed, so that smart casts do not apply to it (rules 7.12 to 7.15), as the program reads
/// it: two reads are written alike if these are equal. What it belongs to may be a value that cannot change.
/// </summary>
/// <param name="Meaning">The variable or member, the type that <c>super</c> means, or <see cref="Self"/>.</param>
/// <param name="Owner">What the member belongs to, or <see langword="null"/>.</param>
internal sealed record ChangeableValue(object Meaning, ChangeableValue? Owner = null)
{
    /// <summary>
    /// The meaning of <c>self</c>.
    /// </summary>
    public static readonly object Self = new();

    // Computed once, because a value can have many parts.
    private readonly int _hashCode = HashCode.Combine(Meaning, Owner);

    /// <summary>
    /// Gets the names by which an assignment changes this part. A backing field is the <c>field</c> of its property.
    /// </summary>
    public ImmutableArray<string> Names => Meaning switch
    {
        BackingFieldSymbol { Property.Name: var name } => [name, "field"],
        PropertySymbol { Name: var name } => [name, "field"],
        ValueSymbol { Name: var name } => [name],
        _ => ["self"],
    };

    /// <summary>
    /// Gets whether <paramref name="isChanged"/> holds for one of the <see cref="Names"/> of this or of what it belongs to.
    /// </summary>
    public bool HasPart(Func<string, bool> isChanged) => Names.Any(isChanged) || Owner?.HasPart(isChanged) == true;

    /// <inheritdoc/>
    public override int GetHashCode() => _hashCode;
}
