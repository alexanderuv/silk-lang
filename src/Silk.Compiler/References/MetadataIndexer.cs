using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A C# indexer as a function, so that the arguments can choose one among several. A use of it calls an accessor of
/// <see cref="Property"/>.
/// </summary>
internal sealed class MetadataIndexer : MetadataFunction
{
    /// <summary>The name of every indexer in Silk.</summary>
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

    public override MetadataProperty Property { get; }

    public override FunctionSymbol? GetMethod => Property.GetMethod;

    public override FunctionSymbol? SetMethod => Property.SetMethod;

    public override IEnumerable<FunctionSymbol> Methods => Property.Methods;

    public override string MemberName => SilkName;

    public override Visibility Visibility => Property.Visibility;

    public override string? DeclarationObstacle => Property.DeclarationObstacle;

    public override bool IsOverride => _accessor.IsOverride;

    // IsAbstract is always false, also for an indexer without a body, because the choice among several on 'super' does
    // not tell those from the others. The accessors of Property answer it.
    public override bool IsVirtual => _accessor.IsVirtual;

    public override bool IsFinal => _accessor.IsFinal;

    public override bool CanBeOverridden => _accessor.CanBeOverridden;

    public override string? ReasonNotToOverride => Property.ReasonNotToOverride;

    /// <summary>
    /// Creates the indexer for a public or <c>protected</c> property with parameters. It has those of an accessor that
    /// its own type declares, not of an inherited one.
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

    public override ImmutableArray<string> IdentifyParameters(ImmutableArray<string> typeArguments)
        => _accessor.IdentifyParameters(typeArguments)[..Parameters.Count];

    public override MetadataFunction WithParametersOf(MetadataFunction declaration) => new MetadataIndexer(this, (MetadataIndexer)declaration);

    public override ParameterDefault ReadDefault(ParameterSymbol parameter) => NamedBy?.ReadDefault(parameter) ?? _accessor.ReadDefault(parameter);
}
