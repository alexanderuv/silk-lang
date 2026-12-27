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

    /// <summary>The annotation of a type about which nothing is said, so that it may be null (rule 7.16).</summary>
    public const byte Unannotated = 0;

    /// <summary>The annotation of a type that is never null.</summary>
    public const byte NotNull = 1;

    /// <summary>The annotation of a type that may be null.</summary>
    public const byte Nullable = 2;

    /// <summary>
    /// Annotates the type of the value that a property or a return value gives. <c>[MaybeNull]</c> and <c>[NotNull]</c>
    /// come before what the type says (rule 10.1.1).
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type.</param>
    /// <param name="attributes">The attributes of the member or return value, if any.</param>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    public static AnnotatedType OfValueRead(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
        => Refine(reader, Annotate(reader, type, attributes, context), attributes, maybeNull: ["MaybeNullAttribute"], notNull: "NotNullAttribute");

    /// <summary>
    /// Annotates the type of the value that a field gives, as <see cref="OfValueRead"/> does. A null that gets into a field stays in it,
    /// so <c>[AllowNull]</c> counts too, unless one of the other attributes says what the field gives (rule 10.1.1).
    /// </summary>
    /// <inheritdoc cref="OfValueRead" path="/param"/>
    public static AnnotatedType OfFieldRead(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
    {
        var read = OfValueRead(reader, type, attributes, context);
        return read.IsRefined ? read : Refine(reader, read, attributes, maybeNull: ["AllowNullAttribute"]);
    }

    /// <summary>
    /// Annotates the type of the value that is assigned to a field. <c>[AllowNull]</c> and <c>[DisallowNull]</c> come before what
    /// the type says (rule 10.1.1).
    /// </summary>
    /// <inheritdoc cref="OfValueRead" path="/param"/>
    public static AnnotatedType OfValueAssigned(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
        => Refine(reader, Annotate(reader, type, attributes, context), attributes, maybeNull: ["AllowNullAttribute"], notNull: "DisallowNullAttribute");

    /// <summary>
    /// Annotates the type of a parameter: that of the values that it takes, as <see cref="OfValueAssigned"/> does, or, for a
    /// <c>ref</c> or <c>out</c> one, that of its variable, which <c>[MaybeNull]</c> and <c>[MaybeNullWhen]</c> say may be null
    /// after a call (rule 10.1.1).
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type.</param>
    /// <param name="attributes">The attributes of the parameter, if any.</param>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    /// <param name="takesVariable">Whether it is a <c>ref</c> or <c>out</c> parameter.</param>
    public static AnnotatedType OfParameter(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context, bool takesVariable)
        => takesVariable
            ? Refine(reader, Annotate(reader, type, attributes, context), attributes, maybeNull: ["MaybeNullAttribute", "MaybeNullWhenAttribute"])
            : OfValueAssigned(reader, type, attributes, context);

    /// <summary>
    /// Adds what the attributes of a <c>ref</c> or <c>out</c> parameter say beyond the type of an argument (rule 10.1.1), to
    /// compare two methods. After a call, a variable with <c>[NotNull]</c> is not null, and one with <c>[AllowNull]</c> may be
    /// null before it.
    /// </summary>
    /// <param name="reader">The metadata that has the parameter.</param>
    /// <param name="annotated">What <see cref="OfParameter"/> says about the parameter.</param>
    /// <param name="attributes">The attributes of the parameter.</param>
    public static AnnotatedType ToCompare(MetadataReader reader, AnnotatedType annotated, CustomAttributeHandleCollection attributes)
    {
        if (annotated.Signature.IsValueType)
            return annotated;

        if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "AllowNullAttribute"))
            annotated = annotated with { TakesNull = true };
        return !annotated.IsRefined && MetadataAttributes.Has(reader, attributes, CodeAnalysis, "NotNullAttribute")
            ? annotated with { Nullability = ValueNullability.NotNull, IsRefined = true }
            : annotated;
    }

    /// <summary>
    /// Finds the results of a call after which the argument for a parameter is not null (rule 10.1.1). <c>[NotNull]</c> and
    /// <c>[NotNullWhen]</c> say so. <c>[MaybeNullWhen]</c> only says that a variable has the type of the parameter after the other
    /// result, so that type must not be one that may be null.
    /// </summary>
    /// <param name="reader">The metadata that has the parameter.</param>
    /// <param name="annotated">What <see cref="OfParameter"/> says about the parameter.</param>
    /// <param name="attributes">The attributes of the parameter.</param>
    /// <param name="takesVariable">Whether it is a <c>ref</c> or <c>out</c> parameter.</param>
    public static CallResults FindResultsWithoutNull(
        MetadataReader reader, AnnotatedType annotated, CustomAttributeHandleCollection attributes, bool takesVariable)
    {
        if (attributes.Count == 0)
            return CallResults.None;

        var isNotNull = MetadataAttributes.Has(reader, attributes, CodeAnalysis, "NotNullAttribute");
        var notNullWhen = MetadataAttributes.ReadCondition(reader, attributes, CodeAnalysis, "NotNullWhenAttribute");
        var maybeNullWhen = MetadataAttributes.ReadCondition(reader, attributes, CodeAnalysis, "MaybeNullWhenAttribute");
        var isMaybeNull = MetadataAttributes.Has(reader, attributes, CodeAnalysis, "MaybeNullAttribute");

        // A type parameter can stand for a type that may be null. Generic types (#11) have to decide this once it is known, so
        // that 'Dictionary<String, String>.TryGetValue' narrows its argument.
        var isTypeWithoutNull = takesVariable
            && annotated is { Declared: ValueNullability.NotNull, WithoutNull: not NullableTypeSymbol, Signature.TypeParameter: null };
        return (IsNotNullAfter(true) ? CallResults.True : CallResults.None) | (IsNotNullAfter(false) ? CallResults.False : CallResults.None);

        // As in C#, [MaybeNull] gives way to [NotNullWhen], but [MaybeNullWhen] for the same result does not.
        bool IsNotNullAfter(bool result)
            => (isMaybeNull || maybeNullWhen != result)
                && (isNotNull || notNullWhen == result || isTypeWithoutNull && !isMaybeNull && maybeNullWhen == !result);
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

    private static AnnotatedType Annotate(MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
        => Annotate(type, attributes is { } own ? MetadataAttributes.ReadNullable(reader, own) : [], context);

    /// <summary>
    /// Changes <paramref name="annotated"/> to a type that may be null if <paramref name="attributes"/> has one of
    /// <paramref name="maybeNull"/>, and otherwise to one that is not if it has <paramref name="notNull"/>.
    /// </summary>
    private static AnnotatedType Refine(
        MetadataReader reader,
        AnnotatedType annotated,
        CustomAttributeHandleCollection? attributes,
        ReadOnlySpan<string> maybeNull,
        string? notNull = null)
    {
        if (annotated.Signature.IsValueType || attributes is not { } flow)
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
                type.IsValueType || annotation == NotNull ? ValueNullability.NotNull : ValueNullability.Nullable,
                parts,
                type)
            {
                IsUnannotated = annotation is null or Unannotated,
            };
        }

        byte? ReadNext() => annotations switch
        {
            [] => context.Value,
            [var forAll] => forAll,
            _ => next < annotations.Length ? annotations[next++] : null,
        };
    }

    private static ArrayTypeSymbol ArrayOf(AnnotatedType element)
        => new(element.WithoutNull, element.Nullability == ValueNullability.Nullable ? ElementNullability.Nullable : ElementNullability.NotNull);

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
