using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A property of a .NET type, or a C# indexer, which is a property with parameters. Its obstacle is about the property
/// and the accessors that it declares: an inherited accessor has its own, which counts only where it is called.
/// </summary>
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
        Getter = getter is null ? null : new MetadataAccessor(Visibility.Public.Keyword, getter);
        Setter = setter is null ? null : new MetadataAccessor(Visibility.Public.Keyword, setter);
        Implemented = implemented;
        ExplicitName = explicitName;
    }

    public override MemberObstacle? OwnObstacle { get; }

    /// <summary>
    /// Gets whether the property has parameters, and so is used through a <see cref="MetadataIndexer"/>.
    /// </summary>
    public bool IsIndexer { get; }

    // There is none if a type of another assembly cannot see the property that this one overrides.
    public override MetadataProperty? Overridden { get; }

    public override IReadOnlyList<ValueMemberSymbol> Implemented { get; } = [];

    public override ExplicitName? ExplicitName { get; }

    public override string MemberName => IsIndexer ? MetadataIndexer.SilkName : Name;

    public MetadataAccessor? Getter { get; }

    public MetadataAccessor? Setter { get; }

    public override FunctionSymbol? GetMethod => Getter?.Method;

    public override FunctionSymbol? SetMethod => Setter?.Method;

    public override Visibility Visibility => (Getter?.Method, Setter?.Method) switch
    {
        ({ IsProtected: false }, _) or (_, { IsProtected: false }) => Visibility.Public,
        (null, null) => Visibility.Private,
        _ => Visibility.Protected,
    };

    public override Visibility SetterVisibility => SetMethod?.Visibility ?? Visibility.Private;

    public override string? SetterKeyword => Setter?.Visibility;

    public override string? ReasonNotToAssign => ReasonWithoutSetter;

    public override bool IsInitOnly => Setter?.Method is { IsInitOnly: true };

    public override bool IsAbstract => Getter?.Method is { IsAbstract: true } || Setter?.Method is { IsAbstract: true };

    public override bool IsFinal => AnyAccessor.IsFinal;

    public override bool CanBeOverridden => AnyAccessor.CanBeOverridden;

    public override string? ReasonNotToOverride => AnyAccessor.ReasonNotToOverride ?? DeclarationObstacle;

    private MetadataMethod AnyAccessor
        => (Getter ?? Setter)?.Method ?? throw new UnreachableException("A property that the program can name has an accessor that it can use.");

    public override bool IsLeftOut => (Getter ?? Setter)?.Method is { IsLeftOut: true } accessor && accessor.DeclaringType == DeclaringType;

    public override string? DeclarationObstacle => IsIndexer ? UndeclarableMember.Indexer
        : Setter?.Method?.DeclarationObstacle ?? Getter?.Method?.DeclarationObstacle ?? UndeclarableMember.Describe(Obstacle);

    /// <summary>Gets whether a derived type of another assembly can use the property.</summary>
    public bool IsVisibleToDerivedTypes => Getter is { IsVisibleToDerivedTypes: true } || Setter is { IsVisibleToDerivedTypes: true };

    public override ValueNullability Nullability => Getter?.Method?.ReturnNullability ?? ValueNullability.NotNull;

    public override bool IsNeverNull => GetMethod is { IsNeverNull: true };

    public override string KindName => "property";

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
    /// Creates the property of a type of a Silk assembly that overrides or explicitly implements others (see
    /// <see cref="InterfaceOverrides"/>).
    /// </summary>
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
    /// Gets whether this property hides those further out that could implement one of an interface: it is public, and
    /// not all the accessors that the interface needs are <c>protected</c>. A missing or internal one hides another
    /// too.
    /// </summary>
    public bool HidesOthersFor(ValueMemberSymbol property)
    {
        return Visibility == Visibility.Public && (HidesAccessor(property.GetMethod, GetMethod) || HidesAccessor(property.SetMethod, SetMethod));

        static bool HidesAccessor(FunctionSymbol? needed, FunctionSymbol? own) => needed is not null && own is not { Visibility: Visibility.Protected };
    }

    /// <summary>
    /// Gets the types of the parameters of an indexer and then that of the property, as
    /// <see cref="MetadataFunction.IdentifyParameters"/> writes them.
    /// </summary>
    public ImmutableArray<string> IdentifySignature(ImmutableArray<string> typeArguments)
        => Getter?.Method is { } getter ? [.. getter.IdentifyParameters(typeArguments), getter.IdentifySignature(typeArguments).ReturnType]
            : Setter?.Method?.IdentifyParameters(typeArguments) ?? [];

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

        // An override that leaves an accessor out does not take it away. It inherits the most derived one that a
        // program can use, if there is one, since they all run the same code.
        var overridden = !MetadataMethod.OverridesAnother(reader, accessor) ? null
            : isIndexer ? FindOverriddenIndexer()
            : declaringType.FindOverriddenProperty(name);
        getter ??= Inherit(static property => property.Getter);
        setter ??= Inherit(static property => property.Setter);

        // The getter says whether what is read may be null, and the property whether what is assigned may be, unless an
        // attribute of the setter says otherwise. The annotations of the elements of an array are those of the
        // property.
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
                MetadataVisibility.Of(reader.GetMethodDefinition(accessor).Attributes).Keyword,
                declaringType.Methods.FirstOrDefault(method => method.Handle == accessor) ?? declaringType.ProtectedMethods.FirstOrDefault(method => method.Handle == accessor));
    }
}

/// <param name="Visibility">The visibility as Silk writes it.</param>
/// <param name="Method">
/// The method that a use of the property calls, or <see langword="null"/> if it is neither public nor <c>protected</c>.
/// </param>
internal sealed record MetadataAccessor(string Visibility, MetadataMethod? Method)
{
    /// <summary>Gets whether a derived type of another assembly can call the accessor.</summary>
    public bool IsVisibleToDerivedTypes => Method is not null;
}
