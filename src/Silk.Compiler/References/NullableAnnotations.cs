using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Reads what .NET members of reference types say about null (rules 10.1 and 10.1.1). A
/// member that says nothing is not one that may be null.
/// </summary>
internal static class NullableAnnotations
{
    private const string CodeAnalysis = "System.Diagnostics.CodeAnalysis";

    // The values of an annotation for a type that is not null, and for one that may be (runtime semantics 10.4).
    private const byte NotNull = 1;
    private const byte Nullable = 2;

    /// <summary>
    /// Gets whether <paramref name="method"/>, which returns a reference type, says that it may
    /// return null. A C# compiler repeats what a property says on the return value of its getter.
    /// </summary>
    public static bool MayReturnNull(MetadataReader reader, MethodDefinitionHandle method)
    {
        var definition = reader.GetMethodDefinition(method);
        byte? annotation = null;
        if (FindReturnValue(reader, definition) is { } returnValue)
        {
            var attributes = returnValue.GetCustomAttributes();
            if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "MaybeNullAttribute"))
                return true;
            if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "NotNullAttribute"))
                return false;

            annotation = OfOutermost(MetadataAttributes.ReadNullable(reader, attributes));
        }

        return (annotation ?? FindContext(reader, definition)) == Nullable;
    }

    /// <summary>
    /// Gets whether <paramref name="field"/>, which is of a reference type, says that it may be null.
    /// </summary>
    public static bool MayBeNull(MetadataReader reader, FieldDefinition field)
        => (OfOutermost(MetadataAttributes.ReadNullable(reader, field.GetCustomAttributes())) ?? FindContext(reader, field.GetDeclaringType())) == Nullable;

    /// <summary>
    /// Adds to <paramref name="type"/>, if it is an array, whether its elements may be null, and
    /// if they are arrays, whether theirs may be.
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type of a field or property, or of what a method returns or takes.</param>
    /// <param name="attributes">The attributes of the field, property, return value or parameter, if any.</param>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    /// <param name="isParameter">
    /// Whether the type is that of a parameter. One that says nothing about null takes an array
    /// that holds nulls, but one that is returned is not said to hold them.
    /// </param>
    public static TypeSymbol AnnotateElements(
        MetadataReader reader, TypeSymbol type, CustomAttributeHandleCollection? attributes, Func<byte?> context, bool isParameter = false)
    {
        if (type is not ArrayTypeSymbol array)
            return type;

        ImmutableArray<byte> annotations = attributes is { } own ? MetadataAttributes.ReadNullable(reader, own) : [];
        return Annotate(array, depth: 1);

        // Every type around an element is an array, which has an annotation too.
        ArrayTypeSymbol Annotate(ArrayTypeSymbol array, int depth)
        {
            if (array.ElementType.IsValueType)
                return array;

            var annotation = annotations switch
            {
                [] => context(),
                [var forAll] => forAll,
                _ => depth < annotations.Length ? annotations[depth] : (byte?)null,
            };
            return new ArrayTypeSymbol(
                array.ElementType is ArrayTypeSymbol element ? Annotate(element, depth + 1) : array.ElementType,
                isParameter ? annotation != NotNull : annotation == Nullable);
        }
    }

    /// <summary>
    /// Finds the annotation of what <paramref name="method"/> returns and takes that has none of its own.
    /// </summary>
    public static byte? FindContext(MetadataReader reader, MethodDefinition method)
        => MetadataAttributes.ReadNullableContext(reader, method.GetCustomAttributes()) ?? FindContext(reader, method.GetDeclaringType());

    private static byte? OfOutermost(ImmutableArray<byte> annotations) => annotations is [var annotation, ..] ? annotation : null;

    /// <summary>
    /// Finds the row that has the attributes of the return value, which is there only if it has any.
    /// </summary>
    private static Parameter? FindReturnValue(MetadataReader reader, MethodDefinition method)
    {
        foreach (var handle in method.GetParameters())
        {
            var parameter = reader.GetParameter(handle);
            if (parameter.SequenceNumber == 0)
                return parameter;
        }

        return null;
    }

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
