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

    // The override whose parameter names and defaults these are, or null if they are this indexer's own.
    private readonly MetadataIndexer? _declaration;

    private MetadataIndexer(MetadataProperty property, MetadataMethod accessor, int parameterCount)
        : base(property.Name, [.. accessor.Parameters.Take(parameterCount)], property.Type, property.DeclaringType, property.Obstacle)
    {
        Property = property;
        _accessor = accessor;
    }

    private MetadataIndexer(MetadataIndexer indexer, MetadataIndexer declaration)
        : base(indexer.Name, indexer.ParametersNamedBy(declaration), indexer.ReturnType, indexer.DeclaringType, indexer.Obstacle)
    {
        Property = indexer.Property;
        _accessor = indexer._accessor;
        _declaration = declaration;
    }

    /// <summary>Gets the property in metadata.</summary>
    public MetadataProperty Property { get; }

    /// <inheritdoc/>
    public override string MemberName => SilkName;

    /// <inheritdoc/>
    public override int Arity => 0;

    /// <inheritdoc/>
    public override bool IsOverride => _accessor.IsOverride;

    /// <summary>
    /// Creates the indexer that <paramref name="property"/>, a public one with parameters, is. Its
    /// parameters are those of an accessor that its own type declares, not of an inherited one.
    /// </summary>
    public static MetadataIndexer Create(MetadataProperty property)
    {
        var getter = property.Getter?.Method;
        var setter = property.Setter?.Method;
        if (getter is not null && (getter.DeclaringType == property.DeclaringType || setter is null))
            return new MetadataIndexer(property, getter, getter.Parameters.Count);

        // The last parameter of a setter is the value.
        return setter is not null
            ? new MetadataIndexer(property, setter, setter.Parameters.Count - 1)
            : throw new BadImageFormatException("A public property has a public accessor.");
    }

    /// <inheritdoc/>
    public override ImmutableArray<string> IdentifyParameters(ImmutableArray<string> typeArguments)
        => _accessor.IdentifyParameters(typeArguments)[..Parameters.Count];

    /// <inheritdoc/>
    public override MetadataFunction WithParametersOf(MetadataFunction declaration) => new MetadataIndexer(this, (MetadataIndexer)declaration);

    /// <inheritdoc/>
    public override ParameterDefault ReadDefault(ParameterSymbol parameter) => _declaration?.ReadDefault(parameter) ?? _accessor.ReadDefault(parameter);
}
