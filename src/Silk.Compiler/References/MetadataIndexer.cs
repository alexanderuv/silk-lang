using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A C# indexer as a function of its arguments, which is how one is chosen among several (rule
/// 4.17.6). A use of it calls the getter or the setter of <see cref="Property"/>.
/// </summary>
internal sealed class MetadataIndexer : MetadataFunction
{
    /// <summary>
    /// The name of an indexer in Silk.
    /// </summary>
    public const string SilkName = "subscript";

    // The accessor that has the parameters.
    private readonly MetadataMethod _accessor;

    private MetadataIndexer(MetadataProperty property, MetadataMethod accessor, ImmutableArray<ParameterSymbol> parameters)
        : base(property.Name, parameters, property.Type, property.DeclaringType, property.Obstacle)
    {
        Property = property;
        _accessor = accessor;
    }

    /// <summary>Gets the property in metadata.</summary>
    public MetadataProperty Property { get; }

    /// <summary>
    /// Gets the types of the parameters as the signature has them, without what annotations say
    /// about null, which an override may say differently.
    /// </summary>
    public IEnumerable<TypeSymbol> ParameterTypes => _accessor.ParameterTypes.Take(Parameters.Count);

    /// <inheritdoc/>
    public override string MemberName => SilkName;

    /// <summary>
    /// Creates the indexer that <paramref name="property"/>, a public one with parameters, is.
    /// </summary>
    public static MetadataIndexer Create(MetadataProperty property)
    {
        if (property.Getter?.Method is { } getter)
            return new MetadataIndexer(property, getter, [.. getter.Parameters]);

        // The last parameter of a setter is the value.
        return property.Setter?.Method is { } setter
            ? new MetadataIndexer(property, setter, [.. setter.Parameters.SkipLast(1)])
            : throw new BadImageFormatException("A public property has a public accessor.");
    }

    /// <inheritdoc/>
    public override ParameterDefault ReadDefault(ParameterSymbol parameter) => _accessor.ReadDefault(parameter);
}
