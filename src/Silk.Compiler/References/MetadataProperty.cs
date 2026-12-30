using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A property of a type declared in a referenced assembly, or a C# indexer, which is a property with parameters. A
/// property that a program uses has at least one accessor that is public or <c>protected</c>.
/// </summary>
/// <remarks>
/// Its <see cref="MetadataValueMember.Obstacle"/> is about the property and the accessors it
/// declares. One that it inherits has its own, which counts only where it is called.
/// </remarks>
internal sealed class MetadataProperty : MetadataValueMember
{
    // There is none for an override in an interface.
    private readonly PropertyDefinitionHandle _handle;

    private MetadataProperty(
        MetadataTypeSymbol declaringType,
        PropertyDefinitionHandle handle,
        string name,
        TypeSymbol type,
        TypeSymbol assignedType,
        bool isIndexer,
        bool isStatic,
        MetadataProperty? overridden,
        MetadataAccessor? getter,
        MetadataAccessor? setter,
        MemberObstacle? ownObstacle)
        : base(declaringType, name, type, assignedType, isStatic, MemberObstacle.Worst(ownObstacle, declaringType.Arity > 0 ? MemberObstacle.GenericTypes : null))
    {
        OwnObstacle = ownObstacle;
        _handle = handle;
        IsIndexer = isIndexer;
        Overridden = overridden;
        Getter = getter;
        Setter = setter;
    }

    private MetadataProperty(
        MetadataTypeSymbol declaringType, string name, TypeSymbol type, MetadataMethod? getter, MetadataMethod? setter, ImmutableArray<ValueMemberSymbol> implemented, ExplicitName? explicitName)
        : base(declaringType, explicitName?.Name ?? name, type, assignedType: type, isStatic: false, MemberObstacle.Worst(getter?.Obstacle, setter?.Obstacle))
    {
        OwnObstacle = Obstacle;
        Getter = getter is null ? null : new MetadataAccessor(MetadataMember.PublicVisibility, getter);
        Setter = setter is null ? null : new MetadataAccessor(MetadataMember.PublicVisibility, setter);
        Implemented = implemented;
        ExplicitName = explicitName;
    }

    /// <inheritdoc/>
    public override MemberObstacle? OwnObstacle { get; }

    /// <summary>Gets whether the property has parameters, and so is used through a <see cref="MetadataIndexer"/>.</summary>
    public bool IsIndexer { get; }

    /// <inheritdoc/>
    /// <remarks>It has none if a type of another assembly cannot see the one that it overrides.</remarks>
    public override MetadataProperty? Overridden { get; }

    /// <inheritdoc/>
    public override IReadOnlyList<ValueMemberSymbol> Implemented { get; } = [];

    /// <inheritdoc/>
    public override ExplicitName? ExplicitName { get; }

    /// <inheritdoc/>
    public override string MemberName => IsIndexer ? MetadataIndexer.SilkName : Name;

    /// <summary>Gets the accessor that reads the property, or <see langword="null"/> if it has none.</summary>
    public MetadataAccessor? Getter { get; }

    /// <summary>Gets the accessor that assigns the property, or <see langword="null"/> if it has none.</summary>
    public MetadataAccessor? Setter { get; }

    /// <inheritdoc/>
    public override FunctionSymbol? GetMethod => Getter?.Method;

    /// <inheritdoc/>
    public override FunctionSymbol? SetMethod => Setter?.Method;

    /// <inheritdoc/>
    public override Visibility Visibility
        => Getter?.Method is { IsProtected: false } || Setter?.Method is { IsProtected: false } ? Visibility.Public : Visibility.Protected;

    /// <inheritdoc/>
    public override Visibility SetterVisibility => SetMethod?.Visibility ?? Visibility.Private;

    /// <inheritdoc/>
    public override string? SetterKeyword => Setter?.Visibility;

    /// <inheritdoc/>
    public override string? ReasonNotToAssign => ReasonWithoutSetter;

    /// <inheritdoc/>
    public override bool IsInitOnly => Setter?.Method is { IsInitOnly: true };

    /// <inheritdoc/>
    public override bool IsAbstract => Getter?.Method is { IsAbstract: true } || Setter?.Method is { IsAbstract: true };

    /// <inheritdoc/>
    public override bool IsFinal => AnyAccessor.IsFinal;

    /// <inheritdoc/>
    public override bool CanBeOverridden => AnyAccessor.CanBeOverridden;

    /// <inheritdoc/>
    public override string? ReasonNotToOverride => AnyAccessor.ReasonNotToOverride ?? DeclarationObstacle;

    private MetadataMethod AnyAccessor
        => (Getter ?? Setter)?.Method ?? throw new UnreachableException("A property that the program can name has an accessor that it can use.");

    /// <inheritdoc/>
    public override bool IsLeftOut => (Getter ?? Setter)?.Method is { IsLeftOut: true } accessor && accessor.DeclaringType == DeclaringType;

    /// <inheritdoc/>
    /// <remarks>It is one of <see cref="UndeclarableMember"/>.</remarks>
    public override string? DeclarationObstacle => IsIndexer ? UndeclarableMember.Indexer
        : Setter?.Method?.DeclarationObstacle ?? Getter?.Method?.DeclarationObstacle ?? UndeclarableMember.Describe(Obstacle);

    /// <summary>
    /// Gets whether a type of another assembly that derives from <see cref="MetadataValueMember.DeclaringType"/>
    /// can use the property.
    /// </summary>
    public bool IsVisibleToDerivedTypes => Getter is { IsVisibleToDerivedTypes: true } || Setter is { IsVisibleToDerivedTypes: true };

    /// <inheritdoc/>
    public override ValueNullability Nullability => Getter?.Method?.ReturnNullability ?? ValueNullability.NotNull;

    /// <inheritdoc/>
    public override bool IsNeverNull => GetMethod is { IsNeverNull: true };

    /// <inheritdoc/>
    public override string KindName => "property";

    /// <inheritdoc/>
    public override ImmutableArray<UsageNotice> UsageNotices
    {
        get
        {
            if (field.IsDefault)
                field = _handle.IsNil ? [] : DeclaringType.Assembly.Read(reader => MetadataAttributes.ReadUsageNotices(reader, reader.GetPropertyDefinition(_handle).GetCustomAttributes()));
            return field;
        }
    }

    /// <summary>
    /// Creates the property of a type of a Silk assembly that overrides or explicitly implements
    /// <paramref name="implemented"/> (see <see cref="InterfaceOverrides"/>).
    /// </summary>
    /// <param name="declaringType">The type.</param>
    /// <param name="name">The name of the property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="getter">Its getter, if it has one.</param>
    /// <param name="setter">Its setter, if it has one.</param>
    /// <param name="implemented">The <see cref="Implemented"/>.</param>
    /// <param name="explicitName">The <see cref="ExplicitName"/>.</param>
    public static MetadataProperty CreateOverride(
        MetadataTypeSymbol declaringType,
        string name,
        TypeSymbol type,
        MetadataMethod? getter,
        MetadataMethod? setter,
        ImmutableArray<ValueMemberSymbol> implemented,
        ExplicitName? explicitName)
        => new(declaringType, name, type, getter, setter, implemented, explicitName);

    /// <summary>
    /// Gets whether this property hides those further out that could implement <paramref name="property"/>, one of an interface
    /// with the same type: it is public, and not all the accessors that the interface needs are <c>protected</c>. One that is
    /// missing, or that only the assembly of the property can use, hides another as well.
    /// </summary>
    public bool HidesOthersFor(ValueMemberSymbol property)
    {
        return Visibility == Visibility.Public && (HidesAccessor(property.GetMethod, GetMethod) || HidesAccessor(property.SetMethod, SetMethod));

        static bool HidesAccessor(FunctionSymbol? needed, FunctionSymbol? own) => needed is not null && own is not { Visibility: Visibility.Protected };
    }

    /// <summary>
    /// Gets the types of the parameters, if this is an indexer, and then that of the property, as
    /// <see cref="MetadataFunction.IdentifyParameters"/> writes them.
    /// </summary>
    /// <param name="typeArguments">The type arguments of <see cref="MetadataValueMember.DeclaringType"/>, or none.</param>
    public ImmutableArray<string> IdentifySignature(ImmutableArray<string> typeArguments)
        => Getter?.Method is { } getter ? [.. getter.IdentifyParameters(typeArguments), getter.IdentifySignature(typeArguments).ReturnType]
            : Setter?.Method?.IdentifyParameters(typeArguments) ?? [];

    /// <summary>
    /// Reads the property <paramref name="handle"/> of <paramref name="declaringType"/>.
    /// </summary>
    /// <param name="reader">The metadata of the assembly of <paramref name="declaringType"/>.</param>
    /// <param name="handle">The property's definition.</param>
    /// <param name="declaringType">The type that declares the property.</param>
    /// <param name="provider">Turns the types of the signature into Silk types.</param>
    public static MetadataProperty Read(
        MetadataReader reader, PropertyDefinitionHandle handle, MetadataTypeSymbol declaringType, SignatureTypeProvider provider)
    {
        var definition = reader.GetPropertyDefinition(handle);
        var name = reader.GetString(definition.Name);
        var signature = definition.DecodeSignature(provider, genericContext: null);
        var type = signature.ReturnType;
        var isIndexer = !signature.ParameterTypes.IsEmpty;

        var accessors = definition.GetAccessors();
        var getter = ReadAccessor(accessors.Getter);
        var setter = ReadAccessor(accessors.Setter);
        var accessor = reader.GetMethodDefinition(accessors.Getter.IsNil ? accessors.Setter : accessors.Getter);
        var attributes = accessor.Attributes;
        var ownObstacles = (getter?.Method?.OwnObstacle, setter?.Method?.OwnObstacle);

        // An override that leaves an accessor out does not take it away. Of those it inherits, it
        // has the most derived one that a program can use, if there is one, since they all run the
        // same code.
        var overridden = !MetadataMethod.OverridesAnother(reader, accessor) ? null
            : isIndexer ? FindOverriddenIndexer()
            : declaringType.FindOverriddenProperty(name);
        getter ??= Inherit(static property => property.Getter);
        setter ??= Inherit(static property => property.Setter);

        // The annotations of the elements of an array are those of the property. What is read is what the getter returns, and what
        // is assigned has the type of the property, unless an attribute of the setter says otherwise.
        var annotated = NullableAnnotations.OfValueRead(reader, type, definition.GetCustomAttributes(), declaringType.NullableContext);
        var assigned = annotated with
        {
            Nullability = setter?.Method is { AnnotatedParameters: [.., { IsRefined: true } taken] } ? taken.Nullability : annotated.Declared,
        };
        if (getter?.Method is { } read)
            annotated = annotated with { Nullability = read.ReturnNullability };

        MemberObstacle?[] obstacles =
        [
            declaringType.UnknownFeatureObstacle,
            MetadataAttributes.RequiresUnknownFeature(reader, definition.GetCustomAttributes()) ? MemberObstacle.UnknownFeature : null,
            type.Obstacle,
            type.IsByReference ? MemberObstacle.RefReturns : null,
            ownObstacles.Item1,
            ownObstacles.Item2,
        ];
        return new MetadataProperty(
            declaringType,
            handle,
            name,
            annotated.Type,
            assigned.Type,
            isIndexer,
            attributes.HasFlag(MethodAttributes.Static),
            overridden,
            getter,
            setter,
            obstacles.Aggregate(MemberObstacle.Worst));

        MetadataAccessor? Inherit(Func<MetadataProperty, MetadataAccessor?> accessorOf)
        {
            for (var property = overridden; property is not null; property = property.Overridden)
            {
                if (accessorOf(property) is { Method.Obstacle: null } usable)
                    return usable;
            }

            return overridden is null ? null : accessorOf(overridden);
        }

        // The accessor that the override does have says what its parameters are.
        MetadataProperty? FindOverriddenIndexer()
            => (getter ?? setter)?.Method is { } accessor
                ? declaringType.FindOverriddenIndexer(accessor.IdentifyParameters([])[..signature.ParameterTypes.Length])
                : null;

        MetadataAccessor? ReadAccessor(MethodDefinitionHandle accessor)
            => accessor.IsNil ? null : new MetadataAccessor(
                MetadataMember.VisibilityOf(reader.GetMethodDefinition(accessor).Attributes),
                declaringType.Methods.FirstOrDefault(method => method.Handle == accessor) ?? declaringType.ProtectedMethods.FirstOrDefault(method => method.Handle == accessor));
    }
}

/// <summary>
/// The getter or setter of a property.
/// </summary>
/// <param name="Visibility">The visibility as Silk writes it.</param>
/// <param name="Method">
/// The method that a use of the property calls, or <see langword="null"/> if it is neither public nor <c>protected</c>.
/// </param>
internal sealed record MetadataAccessor(string Visibility, MetadataMethod? Method)
{
    /// <summary>
    /// Gets whether a type of another assembly that derives from the declaring one can call the accessor.
    /// </summary>
    public bool IsVisibleToDerivedTypes => Method is not null;
}
