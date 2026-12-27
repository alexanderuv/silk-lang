using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// What the emitter writes about null for the types in a signature, as <c>[Nullable]</c> and <c>[NullableContext]</c> (runtime
/// semantics 10.4). <see cref="NullableAnnotations"/> reads it from other assemblies.
/// </summary>
internal static class NullabilityAnnotation
{
    /// <summary>
    /// Gets the annotation of <paramref name="type"/>: a value for each reference type in it, from the outside in, or just one if
    /// all are the same, or none if there is no reference type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="isPlatform">Whether it is a platform type, about which .NET says nothing (rule 7.16).</param>
    public static ImmutableArray<byte> Of(TypeSymbol type, bool isPlatform)
    {
        if (type.IsValueType || !type.HasValue)
            return [];

        ImmutableArray<byte> annotation = [isPlatform ? NullableAnnotations.Unannotated : type is NullableTypeSymbol ? NullableAnnotations.Nullable : NullableAnnotations.NotNull];
        if (type.DotNetType is ArrayTypeSymbol array)
            annotation = [.. annotation, .. OfArrayElement(array)];
        return annotation.All(value => value == annotation[0]) ? [annotation[0]] : annotation;
    }

    private static ImmutableArray<byte> OfArrayElement(ArrayTypeSymbol array)
    {
        // The values of an array in an array must all be there, because only the whole annotation can be shortened.
        if (array.ElementType.IsValueType)
            return [];

        var element = array.ElementNullability switch
        {
            ElementNullability.NotNull => NullableAnnotations.NotNull,
            ElementNullability.Unannotated => NullableAnnotations.Unannotated,
            _ => NullableAnnotations.Nullable,
        };
        return array.ElementType is ArrayTypeSymbol inner ? [element, .. OfArrayElement(inner)] : [element];
    }

    /// <summary>
    /// Gets the value that most of <paramref name="annotations"/> consist of, for the <c>[NullableContext]</c> of what they are
    /// in, so that these need no <c>[Nullable]</c>.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> if none of them has only one value.</returns>
    public static byte? FindMostCommon(IEnumerable<ImmutableArray<byte>> annotations)
        => annotations
            .Where(static annotation => annotation.Length == 1)
            .CountBy(static annotation => annotation[0])
            .OrderByDescending(static count => count.Value)
            .ThenBy(static count => count.Key)
            .Select(static count => (byte?)count.Key)
            .FirstOrDefault();

    /// <summary>
    /// Gets whether a <c>[Nullable]</c> has to say <paramref name="annotation"/>, because <paramref name="context"/>, the value
    /// of the closest <c>[NullableContext]</c>, does not.
    /// </summary>
    public static bool IsNeeded(ImmutableArray<byte> annotation, byte? context)
        => !annotation.IsEmpty && (annotation is not [var value] || value != context);
}
