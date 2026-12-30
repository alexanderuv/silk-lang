using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// What the emitter writes about null for the types in a signature. <see cref="NullableAnnotations"/> reads it from
/// other assemblies.
/// </summary>
internal static class NullabilityAnnotation
{
    /// <summary>
    /// Gets a value for each reference type in <paramref name="type"/>, from the outside in, or just one if all are the
    /// same.
    /// </summary>
    public static ImmutableArray<byte> Of(TypeSymbol type)
    {
        if (type.IsValueType || !type.HasValue)
            return [];

        ImmutableArray<byte> annotation = [type is NullableTypeSymbol ? NullableAnnotations.Nullable : NullableAnnotations.NotNull];
        if (type.DotNetType is ArrayTypeSymbol array)
            annotation = [.. annotation, .. OfArrayElement(array)];
        return annotation.All(value => value == annotation[0]) ? [annotation[0]] : annotation;
    }

    private static ImmutableArray<byte> OfArrayElement(ArrayTypeSymbol array)
    {
        // The values of an array in an array must all be there, because only the whole annotation can be shortened.
        if (array.ElementType.IsValueType)
            return [];

        var element = array.ElementNullability == ElementNullability.NotNull ? NullableAnnotations.NotNull : NullableAnnotations.Nullable;
        return array.ElementType is ArrayTypeSymbol inner ? [element, .. OfArrayElement(inner)] : [element];
    }

    /// <summary>
    /// Finds the value that most annotations consist of, or <see langword="null"/> if none has only one value.
    /// </summary>
    public static byte? FindMostCommon(IEnumerable<ImmutableArray<byte>> annotations)
        => annotations
            .Where(static annotation => annotation.Length == 1)
            .CountBy(static annotation => annotation[0])
            .OrderByDescending(static count => count.Value)
            .ThenBy(static count => count.Key)
            .Select(static count => (byte?)count.Key)
            .FirstOrDefault();

    /// <summary>
    /// Gets whether an annotation has to be written, because the closest <c>[NullableContext]</c> does not say the
    /// same.
    /// </summary>
    public static bool IsNeeded(ImmutableArray<byte> annotation, byte? context)
        => !annotation.IsEmpty && (annotation is not [var value] || value != context);
}
