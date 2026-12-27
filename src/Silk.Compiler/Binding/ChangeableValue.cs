using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A value that another read may find changed, so that smart casts do not apply to it (rules 7.12 to 7.15), as the program reads
/// it: two reads are written alike if these are equal. A part of one that has parts itself may be a value that cannot change.
/// </summary>
/// <param name="Meaning">
/// The variable, member, function, operator or constant, the type that <c>super</c> means, the index of the parameter that an
/// argument fills, or a <see cref="ValueKind"/>.
/// </param>
/// <param name="Owner">What the member or element belongs to, the value of an argument, or <see langword="null"/>.</param>
/// <param name="Arguments">The first argument, or the one after an argument, or <see langword="null"/> if there is none.</param>
internal sealed record ChangeableValue(object Meaning, ChangeableValue? Owner = null, ChangeableValue? Arguments = null)
{
    /// <summary>
    /// The name that stands for the elements of all arrays and indexers among the <see cref="Names"/>.
    /// </summary>
    public const string NameOfElement = "[]";

    // Computed once, because a value can have many parts.
    private readonly int _hashCode = HashCode.Combine(Meaning, Owner, Arguments);

    /// <summary>
    /// Gets the names by which an assignment changes this part. A backing field is the <c>field</c> of its property.
    /// </summary>
    public ImmutableArray<string> Names => Meaning switch
    {
        ValueKind.Element or MetadataProperty { IsIndexer: true } => [NameOfElement],
        BackingFieldSymbol { Property.Name: var name } => [name, "field"],
        PropertySymbol { Name: var name } => [name, "field"],
        ValueSymbol { Name: var name } and not FunctionSymbol => [name],
        ValueKind.Self or TypeSymbol => ["self"],
        _ => [],
    };

    /// <summary>
    /// Gets whether <paramref name="isChanged"/> holds for one of the <see cref="Names"/> of this or of its parts.
    /// </summary>
    public bool HasPart(Func<string, bool> isChanged)
        => Names.Any(isChanged) || Owner?.HasPart(isChanged) == true || Arguments?.HasPart(isChanged) == true;

    /// <inheritdoc/>
    public override int GetHashCode() => _hashCode;
}

/// <summary>
/// What a <see cref="ChangeableValue"/> without a name is.
/// </summary>
internal enum ValueKind
{
    /// <summary><c>self</c>.</summary>
    Self,

    /// <summary>An element of an array.</summary>
    Element,

    /// <summary>A safe call of its owner, a member that is never null itself.</summary>
    Nullable,
}
