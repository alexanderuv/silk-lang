using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>A field or constant of a .NET type. A member of an enum is a constant of the enum type.</summary>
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
        Visibility = MetadataVisibility.Of(attributes).Visibility ?? Visibility.Private;
        IsConstant = attributes.HasFlag(FieldAttributes.Literal);
        IsReadOnly = attributes.HasFlag(FieldAttributes.InitOnly);
        IsVolatile = isVolatile;
        Nullability = annotated.Nullability;
        IsUnannotated = annotated.IsUnannotated;
        Constant = constant;
    }

    public FieldDefinitionHandle Handle { get; }

    public override Visibility Visibility { get; }

    /// <summary>Gets whether this is a constant, which has a value but no storage.</summary>
    public bool IsConstant { get; }

    /// <summary>
    /// Gets the value of a constant without an obstacle. It has the underlying type for one of an enum, and <c>Int</c>
    /// or <c>UInt32</c> for an <c>NInt</c> or <c>NUInt</c>.
    /// </summary>
    public ConstantValue? Constant { get; }

    public bool IsReadOnly { get; }

    /// <summary>Gets whether every read and write of the field must be a <c>volatile</c> one.</summary>
    public bool IsVolatile { get; }

    public override ValueNullability Nullability { get; }

    /// <summary>Gets whether the value may be null only because the field says nothing about that.</summary>
    public bool IsUnannotated { get; }

    public override string KindName => IsConstant ? "constant" : "field";

    public override string? ReasonNotToAssign => IsConstant ? "is a constant" : IsReadOnly ? "is a read-only field" : null;

    public override ImmutableArray<UsageNotice> UsageNotices
    {
        get
        {
            if (field.IsDefault)
                field = DeclaringType.Assembly.Read(reader => MetadataAttributes.ReadUsageNotices(reader, reader.GetFieldDefinition(Handle).GetCustomAttributes()));
            return field;
        }
    }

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
