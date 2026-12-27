using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Reads what .NET members say about null for the types in their signatures (rules 10.1 and 10.1.1).
/// </summary>
internal static class NullableAnnotations
{
    private const string CodeAnalysis = "System.Diagnostics.CodeAnalysis";

    /// <summary>The annotation of a type about which nothing is said (runtime semantics 10.4).</summary>
    public const byte Unannotated = 0;

    /// <summary>The annotation of a type that is never null.</summary>
    public const byte NotNull = 1;

    /// <summary>The annotation of a type that may be null.</summary>
    public const byte Nullable = 2;

    /// <summary>
    /// Annotates the type of the value that a field, a property or a return value gives. <c>[MaybeNull]</c> and <c>[NotNull]</c>
    /// come before what the type says (rule 10.1.1).
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type.</param>
    /// <param name="attributes">The attributes of the field, property or return value, if any.</param>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    public static AnnotatedType OfValueRead(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
        => Annotate(reader, type, attributes, context, maybeNull: ["MaybeNullAttribute"], notNull: "NotNullAttribute");

    /// <summary>
    /// Annotates the type of a parameter: that of the values that it takes, or, for a <c>ref</c> or <c>out</c> one, that of its
    /// variable, which <c>[MaybeNull]</c> and <c>[MaybeNullWhen]</c> say may be null after a call (rule 10.1.1).
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type.</param>
    /// <param name="attributes">The attributes of the parameter, if any.</param>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    /// <param name="takesVariable">Whether it is a <c>ref</c> or <c>out</c> parameter.</param>
    public static AnnotatedType OfParameter(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context, bool takesVariable)
        => Annotate(reader, type, attributes, context, maybeNull: takesVariable ? ["MaybeNullAttribute", "MaybeNullWhenAttribute"] : ["AllowNullAttribute"]);

    /// <summary>
    /// Adds what the attributes of a parameter say beyond the type of an argument (rule 10.1.1), to compare two methods. After a
    /// call, a variable with <c>[NotNull]</c> is not null, and one with <c>[AllowNull]</c> may be null before it. A setter with
    /// <c>[DisallowNull]</c> does not take null.
    /// </summary>
    /// <param name="reader">The metadata that has the parameter.</param>
    /// <param name="annotated">What <see cref="OfParameter"/> says about the parameter.</param>
    /// <param name="attributes">The attributes of the parameter.</param>
    /// <param name="takesVariable">Whether it is a <c>ref</c> or <c>out</c> parameter, and not that of a setter.</param>
    public static AnnotatedType ToCompare(MetadataReader reader, AnnotatedType annotated, CustomAttributeHandleCollection attributes, bool takesVariable)
    {
        if (annotated.Signature.IsValueType)
            return annotated;

        if (takesVariable && MetadataAttributes.Has(reader, attributes, CodeAnalysis, "AllowNullAttribute"))
            annotated = annotated with { TakesNull = true };
        return !annotated.IsRefined && MetadataAttributes.Has(reader, attributes, CodeAnalysis, takesVariable ? "NotNullAttribute" : "DisallowNullAttribute")
            ? annotated with { Nullability = ValueNullability.NotNull, IsRefined = true }
            : annotated;
    }

    /// <summary>
    /// Annotates the type arguments of the base class of <paramref name="type"/>, whose own annotation is that of its base class.
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type.</param>
    /// <param name="provider">Turns the type arguments into Silk types.</param>
    /// <param name="context">Finds the annotation of a type argument that has none of its own.</param>
    /// <returns>The type arguments, or none if the base class is not a constructed one.</returns>
    public static ImmutableArray<AnnotatedType> OfBaseTypeArguments(
        MetadataReader reader, TypeDefinition type, SignatureTypeProvider provider, Lazy<byte?> context)
        => type.BaseType is { Kind: HandleKind.TypeSpecification } baseType
            ? Annotate(
                reader.GetTypeSpecification((TypeSpecificationHandle)baseType).DecodeSignature(provider, genericContext: null),
                MetadataAttributes.ReadNullable(reader, type.GetCustomAttributes()),
                context).Parts
            : [];

    private static AnnotatedType Annotate(
        MetadataReader reader,
        SignatureType type,
        CustomAttributeHandleCollection? attributes,
        Lazy<byte?> context,
        ReadOnlySpan<string> maybeNull,
        string? notNull = null)
    {
        var annotated = Annotate(type, attributes is { } own ? MetadataAttributes.ReadNullable(reader, own) : [], context);
        if (type.IsValueType || attributes is not { } flow)
            return annotated;

        foreach (var name in maybeNull)
        {
            if (MetadataAttributes.Has(reader, flow, CodeAnalysis, name))
                return annotated with { Nullability = ValueNullability.Nullable, IsRefined = true };
        }

        return notNull is not null && MetadataAttributes.Has(reader, flow, CodeAnalysis, notNull)
            ? annotated with { Nullability = ValueNullability.NotNull, IsRefined = true }
            : annotated;
    }

    /// <summary>
    /// Annotates <paramref name="type"/> with <paramref name="annotations"/>: none, for those of <paramref name="context"/>, one
    /// for every type in it, or one for each, from the outside in and from left to right (runtime semantics 10.4).
    /// </summary>
    internal static AnnotatedType Annotate(SignatureType type, ImmutableArray<byte> annotations, Lazy<byte?> context)
    {
        var next = 0;
        return Visit(type);

        AnnotatedType Visit(SignatureType type)
        {
            // A constructed value type and a pointer have an annotation too, which says nothing.
            var annotation = type.HasAnnotation ? ReadNext() : null;
            ImmutableArray<AnnotatedType> parts = type switch
            {
                { TypeArguments: { IsDefault: false } arguments } => [.. arguments.Select(Visit)],
                { ElementType: { } element } => [Visit(element)],
                _ => [],
            };
            return new AnnotatedType(
                type.Type is ArrayTypeSymbol ? ArrayOf(parts[0]) : type.Type,
                type.IsValueType ? ValueNullability.NotNull : ToNullability(annotation),
                parts,
                type);
        }

        byte? ReadNext() => annotations switch
        {
            [] => context.Value,
            [var forAll] => forAll,
            _ => next < annotations.Length ? annotations[next++] : null,
        };
    }

    private static ArrayTypeSymbol ArrayOf(AnnotatedType element) => new(element.Unannotated, element.Nullability switch
    {
        ValueNullability.NotNull => ElementNullability.NotNull,
        ValueNullability.Nullable => ElementNullability.Nullable,
        _ => ElementNullability.Unannotated,
    });

    private static ValueNullability ToNullability(byte? annotation) => annotation switch
    {
        NotNull => ValueNullability.NotNull,
        Nullable => ValueNullability.Nullable,
        _ => ValueNullability.Unannotated,
    };

    /// <summary>
    /// Finds the annotation of what <paramref name="method"/>, one of <paramref name="declaringType"/>, returns and takes that
    /// has none of its own.
    /// </summary>
    public static Lazy<byte?> ContextOf(MetadataReader reader, MethodDefinition method, MetadataTypeSymbol declaringType)
        => new(() => MetadataAttributes.ReadNullableContext(reader, method.GetCustomAttributes()) ?? declaringType.NullableContext.Value);

    /// <summary>
    /// Finds the annotation of the members of <paramref name="type"/> that have none of their
    /// own: that of the type, of the innermost type around it that has one, or of the module.
    /// </summary>
    public static byte? FindContext(MetadataReader reader, TypeDefinitionHandle type)
    {
        for (; !type.IsNil; type = reader.GetTypeDefinition(type).GetDeclaringType())
        {
            if (MetadataAttributes.ReadNullableContext(reader, reader.GetTypeDefinition(type).GetCustomAttributes()) is { } context)
                return context;
        }

        return MetadataAttributes.ReadNullableContext(reader, reader.GetCustomAttributes(EntityHandle.ModuleDefinition));
    }
}
