using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A field or constant of a type declared in a referenced assembly. A member of an enum
/// is a constant of the enum type.
/// </summary>
internal sealed class MetadataField : MetadataValueMember, IFieldSymbol
{
    private MetadataField(
        MetadataTypeSymbol declaringType,
        FieldDefinitionHandle handle,
        string name,
        TypeSymbol type,
        TypeSymbol assignedType,
        FieldAttributes attributes,
        bool isVolatile,
        AnnotatedType annotated,
        ConstantValue? constant,
        MemberObstacle? obstacle)
        : base(declaringType, name, type, assignedType, attributes.HasFlag(FieldAttributes.Static), obstacle)
    {
        Handle = handle;
        IsConstant = attributes.HasFlag(FieldAttributes.Literal);
        IsReadOnly = attributes.HasFlag(FieldAttributes.InitOnly);
        IsVolatile = isVolatile;
        Nullability = annotated.Nullability;
        IsUnannotated = annotated.IsUnannotated;
        Constant = constant;
    }

    /// <summary>Gets the field's definition in the assembly of <see cref="MetadataValueMember.DeclaringType"/>.</summary>
    public FieldDefinitionHandle Handle { get; }

    /// <summary>Gets whether this is a constant, which has a value but no storage.</summary>
    public bool IsConstant { get; }

    /// <summary>
    /// Gets the value of a constant, of the underlying type if it is one of an enum and of
    /// <c>Int</c> or <c>UInt32</c> if it is an <c>NInt</c> or <c>NUInt</c>, or
    /// <see langword="null"/> if this is not a constant.
    /// </summary>
    public ConstantValue? Constant { get; }

    /// <summary>Gets whether only a constructor or initializer of the declaring type assigns the field.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Gets whether every read and write of the field must be a <c>volatile</c> one.</summary>
    public bool IsVolatile { get; }

    /// <inheritdoc/>
    public override ValueNullability Nullability { get; }

    /// <summary>Gets whether the value may be null only because the field says nothing about that.</summary>
    public bool IsUnannotated { get; }

    /// <inheritdoc/>
    public override string KindName => IsConstant ? "constant" : "field";

    /// <inheritdoc/>
    public override string? ReasonNotToAssign => IsConstant ? "is a constant" : IsReadOnly ? "is a read-only field" : null;

    /// <inheritdoc/>
    public override ImmutableArray<UsageNotice> UsageNotices
    {
        get
        {
            if (field.IsDefault)
                field = DeclaringType.Assembly.Read(reader => MetadataAttributes.ReadUsageNotices(reader, reader.GetFieldDefinition(Handle).GetCustomAttributes()));
            return field;
        }
    }

    /// <summary>
    /// Reads the field <paramref name="handle"/> of <paramref name="declaringType"/>.
    /// </summary>
    /// <param name="reader">The metadata of the assembly of <paramref name="declaringType"/>.</param>
    /// <param name="handle">The field's definition.</param>
    /// <param name="declaringType">The type that declares the field.</param>
    /// <param name="provider">Turns the type of the field into a Silk type.</param>
    public static MetadataField Read(
        MetadataReader reader, FieldDefinitionHandle handle, MetadataTypeSymbol declaringType, SignatureTypeProvider provider)
    {
        var definition = reader.GetFieldDefinition(handle);
        var type = definition.DecodeSignature(provider, genericContext: null);
        if (type.Type == TypeSymbol.Unit)
            throw new BadImageFormatException("Only a return type is 'void'.");

        var customAttributes = definition.GetCustomAttributes();
        MemberObstacle?[] obstacles =
        [
            declaringType.UnknownFeatureObstacle,
            MetadataAttributes.RequiresUnknownFeature(reader, customAttributes) ? MemberObstacle.UnknownFeature : null,
            declaringType.Arity > 0 ? MemberObstacle.GenericTypes : null,
            // Metadata has the storage of a C# `fixed` buffer, but C# gives the field a pointer type.
            MetadataAttributes.HasFixedBuffer(reader, customAttributes) ? MemberObstacle.Pointer : null,
            type.Obstacle,
        ];
        var obstacle = obstacles.Aggregate(MemberObstacle.Worst);
        var annotated = NullableAnnotations.OfFieldRead(reader, type, customAttributes, declaringType.NullableContext);
        ConstantValue? constant = null;
        if (definition.Attributes.HasFlag(FieldAttributes.Literal) && obstacle is null)
        {
            constant = MetadataConstant.Read(reader, definition.GetDefaultValue());
            if (constant.IsNull ? type.Type.IsValueType : !CanBeConstantOf(constant, type.Type))
                throw new BadImageFormatException("A constant has a value of its own type.");

            // Without an annotation, the value says whether it is null.
            if (annotated.IsUnannotated && !constant.IsNull)
                annotated = annotated with { Nullability = ValueNullability.NotNull };
        }

        return new MetadataField(
            declaringType,
            handle,
            reader.GetString(definition.Name),
            annotated.Type,
            NullableAnnotations.OfValueAssigned(reader, type, customAttributes, declaringType.NullableContext).Type,
            definition.Attributes,
            type.IsVolatile,
            annotated,
            constant,
            obstacle);
    }

    /// <summary>
    /// Gets whether metadata has <paramref name="value"/> for a constant of type <paramref name="type"/>.
    /// </summary>
    private static bool CanBeConstantOf(ConstantValue value, TypeSymbol type) => type switch
    {
        // C# has constants of these types, in as many bits as every platform has.
        PrimitiveTypeSymbol { SpecialType: SpecialType.NInt } => value.Type == SpecialType.Int,
        PrimitiveTypeSymbol { SpecialType: SpecialType.NUInt } => value.Type == SpecialType.UInt32,
        PrimitiveTypeSymbol primitive => primitive.SpecialType == value.Type,
        MetadataTypeSymbol { Kind: MetadataTypeKind.Enum } => value.Type != SpecialType.String,
        _ => false,
    };
}
