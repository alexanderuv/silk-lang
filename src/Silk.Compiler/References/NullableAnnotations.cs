using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>Reads what .NET members say about null for the types in their signatures.</summary>
internal static class NullableAnnotations
{
    private const string CodeAnalysis = "System.Diagnostics.CodeAnalysis";

    /// <summary>The annotation of a type about which nothing is said, so that it may be null.</summary>
    public const byte Unannotated = 0;

    public const byte NotNull = 1;

    public const byte Nullable = 2;

    /// <summary>
    /// Annotates the type of the value that a property or a function gives. <c>[MaybeNull]</c> and <c>[NotNull]</c>
    /// come before what the type says.
    /// </summary>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    public static AnnotatedType OfValueRead(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
        => Refine(reader, Annotate(reader, type, attributes, context), attributes, maybeNull: ["MaybeNullAttribute"], notNull: "NotNullAttribute");

    /// <summary>
    /// Annotates the type of the value that a field gives. A null that gets into a field stays in it, so
    /// <c>[AllowNull]</c> counts too, unless <c>[MaybeNull]</c> or <c>[NotNull]</c> says what the field gives.
    /// </summary>
    public static AnnotatedType OfFieldRead(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
    {
        var read = OfValueRead(reader, type, attributes, context);
        return read.IsRefined ? read : Refine(reader, read, attributes, maybeNull: ["AllowNullAttribute"]);
    }

    /// <summary>
    /// Annotates the type of the value that is assigned to a field. <c>[AllowNull]</c> and <c>[DisallowNull]</c> come
    /// before what the type says.
    /// </summary>
    public static AnnotatedType OfValueAssigned(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context)
        => Refine(reader, Annotate(reader, type, attributes, context), attributes, maybeNull: ["AllowNullAttribute"], notNull: "DisallowNullAttribute");

    /// <summary>
    /// Annotates the type of a parameter like that of a field that is assigned. For a <c>ref</c> or <c>out</c> one, it
    /// is the type of its variable, which <c>[MaybeNull]</c> and <c>[MaybeNullWhen]</c> say may be null after a call.
    /// </summary>
    /// <param name="takesVariable">Whether it is a <c>ref</c> or <c>out</c> parameter.</param>
    public static AnnotatedType OfParameter(
        MetadataReader reader, SignatureType type, CustomAttributeHandleCollection? attributes, Lazy<byte?> context, bool takesVariable)
        => takesVariable
            ? Refine(reader, Annotate(reader, type, attributes, context), attributes, maybeNull: ["MaybeNullAttribute", "MaybeNullWhenAttribute"])
            : OfValueAssigned(reader, type, attributes, context);

    /// <summary>
    /// Adds what the attributes of a <c>ref</c> or <c>out</c> parameter say beyond the type of an argument, to compare
    /// two methods. A variable with <c>[AllowNull]</c> may be null before a call, and one with <c>[NotNull]</c> is not
    /// after it.
    /// </summary>
    /// <param name="annotated">What <see cref="OfParameter"/> says about the parameter.</param>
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
    /// Finds the results of a call after which the argument for a parameter is not null. <c>[MaybeNullWhen]</c> only
    /// says that a variable has the type of the parameter after the other result, so that type must be one without
    /// null.
    /// </summary>
    /// <param name="annotated">What <see cref="OfParameter"/> says about the parameter.</param>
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

        // A type parameter can stand for a type that may be null. When Silk supports generic types, this has to be
        // decided for the type argument, so that 'Dictionary<String, String>.TryGetValue' narrows its argument.
        var isTypeWithoutNull = takesVariable
            && annotated is { Declared: ValueNullability.NotNull, WithoutNull: not NullableTypeSymbol, Signature.TypeParameter: null };
        return (IsNotNullAfter(true) ? CallResults.True : CallResults.None) | (IsNotNullAfter(false) ? CallResults.False : CallResults.None);

        // As in C#, [MaybeNull] gives way to [NotNullWhen], but [MaybeNullWhen] for the same result does not.
        bool IsNotNullAfter(bool result)
            => (isMaybeNull || maybeNullWhen != result)
                && (isNotNull || notNullWhen == result || isTypeWithoutNull && !isMaybeNull && maybeNullWhen == !result);
    }

    /// <summary>
    /// Annotates the type arguments of the base class of a type, if it has any. The annotation of the type is for its
    /// base class.
    /// </summary>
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
    /// Makes the type one that may be null if there is one of the attributes <paramref name="maybeNull"/>, and
    /// otherwise one that is not if there is <paramref name="notNull"/>.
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

    /// <param name="annotations">
    /// One for every type in the type, or one for each, from the outside in and from left to right, or none, so that
    /// <paramref name="context"/> decides.
    /// </param>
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
    /// Finds the annotation of the types in the signature of a method that have none of their own.
    /// </summary>
    public static Lazy<byte?> ContextOf(MetadataReader reader, MethodDefinition method, MetadataTypeSymbol declaringType)
        => new(() => MetadataAttributes.ReadNullableContext(reader, method.GetCustomAttributes()) ?? declaringType.NullableContext.Value);

    /// <summary>
    /// Finds the annotation of the members of a type that have none of their own: that of the type, of the innermost
    /// type around it that has one, or of the module.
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
