using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A C# indexer as a function of its arguments, which is how one is chosen among several.
/// A use of it calls the getter or the setter of <see cref="Property"/>.
/// </summary>
internal sealed class MetadataIndexer : MetadataFunction
{
    /// <summary>
    /// The name of an indexer in Silk.
    /// </summary>
    public const string SilkName = "subscript";

    // The accessor that has the parameters.
    private readonly MetadataMethod _accessor;

    private MetadataIndexer(MetadataProperty property, MetadataMethod accessor, int parameterCount, MemberObstacle? obstacle)
        : base(property.Name, [.. accessor.Parameters.Take(parameterCount)], property.Type, property.DeclaringType, obstacle)
    {
        Property = property;
        _accessor = accessor;
    }

    private MetadataIndexer(MetadataIndexer indexer, MetadataIndexer declaration)
        : base(indexer.Name, indexer.ParametersNamedBy(declaration), indexer.ReturnType, indexer.DeclaringType, indexer.Obstacle)
    {
        Property = indexer.Property;
        _accessor = indexer._accessor;
        NamedBy = declaration;
    }

    /// <inheritdoc/>
    public override MetadataProperty Property { get; }

    /// <inheritdoc/>
    public override FunctionSymbol? GetMethod => Property.GetMethod;

    /// <inheritdoc/>
    public override FunctionSymbol? SetMethod => Property.SetMethod;

    /// <inheritdoc/>
    public override IEnumerable<FunctionSymbol> Methods => Property.Methods;

    /// <inheritdoc/>
    public override string MemberName => SilkName;

    /// <inheritdoc/>
    public override string? DeclarationObstacle => Property.DeclarationObstacle;

    /// <inheritdoc/>
    public override bool IsOverride => _accessor.IsOverride;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="MemberSymbol.IsAbstract"/> is always <see langword="false"/> here, also for an indexer without a body: the
    /// choice among several on <c>super</c> does not tell those from the others. The accessors of <see cref="Property"/>
    /// answer it.
    /// </remarks>
    public override bool IsVirtual => _accessor.IsVirtual;

    /// <inheritdoc/>
    public override bool IsFinal => _accessor.IsFinal;

    /// <inheritdoc/>
    public override bool CanBeOverridden => _accessor.CanBeOverridden;

    /// <inheritdoc/>
    public override string? ReasonNotToOverride => Property.ReasonNotToOverride;

    /// <summary>
    /// Creates the indexer that <paramref name="property"/>, a public or <c>protected</c> one with parameters, is.
    /// Its parameters are those of an accessor that its own type declares, not of an inherited one.
    /// </summary>
    public static MetadataIndexer Create(MetadataProperty property)
    {
        var getter = property.Getter?.Method;
        var setter = property.Setter?.Method;
        if (getter is not null && (getter.DeclaringType == property.DeclaringType || setter is null))
            return new MetadataIndexer(property, getter, getter.Parameters.Count, property.Obstacle);

        // The last parameter of a setter is the value.
        return setter is not null
            ? new MetadataIndexer(property, setter, setter.Parameters.Count - 1, property.Obstacle)
            : throw new BadImageFormatException("A public property has a public accessor, and a protected one a protected accessor.");
    }

    /// <inheritdoc/>
    public override ImmutableArray<string> IdentifyParameters(ImmutableArray<string> typeArguments)
        => _accessor.IdentifyParameters(typeArguments)[..Parameters.Count];

    /// <inheritdoc/>
    public override MetadataFunction WithParametersOf(MetadataFunction declaration) => new MetadataIndexer(this, (MetadataIndexer)declaration);

    /// <inheritdoc/>
    public override ParameterDefault ReadDefault(ParameterSymbol parameter) => NamedBy?.ReadDefault(parameter) ?? _accessor.ReadDefault(parameter);
}
