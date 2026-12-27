using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Reads what .NET members of reference types say about null (rules 10.1 and 10.1.1).
/// </summary>
internal static class NullableAnnotations
{
    private const string CodeAnalysis = "System.Diagnostics.CodeAnalysis";

    // The values of an annotation for a type that is not null, and for one that may be (runtime semantics 10.4).
    private const byte NotNull = 1;
    private const byte Nullable = 2;

    /// <summary>
    /// Gets what <paramref name="method"/>, which returns a reference type, says about null for the
    /// value it returns. A C# compiler repeats what a property says on the return value of its getter.
    /// </summary>
    public static ValueNullability OfReturnValue(MetadataReader reader, MethodDefinitionHandle method)
    {
        var definition = reader.GetMethodDefinition(method);
        byte? annotation = null;
        if (FindParameter(reader, definition, sequenceNumber: 0) is { } returnValue)
            annotation = OfValueRead(reader, returnValue.GetCustomAttributes());

        return ToNullability(annotation ?? FindContext(reader, definition));
    }

    /// <summary>
    /// Gets whether the parameter <paramref name="ordinal"/> of <paramref name="method"/>, a
    /// <c>ref</c> or <c>out</c> one of a reference type, says that its variable may be null after a call.
    /// </summary>
    public static bool MayAssignNull(MetadataReader reader, MethodDefinitionHandle method, int ordinal)
    {
        var definition = reader.GetMethodDefinition(method);
        byte? annotation = null;
        if (FindParameter(reader, definition, ordinal + 1) is { } parameter)
        {
            var attributes = parameter.GetCustomAttributes();
            if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "MaybeNullAttribute")
                || MetadataAttributes.Has(reader, attributes, CodeAnalysis, "MaybeNullWhenAttribute"))
            {
                return true;
            }

            annotation = OfOutermost(MetadataAttributes.ReadNullable(reader, attributes));
        }

        return (annotation ?? FindContext(reader, definition)) == Nullable;
    }

    /// <summary>
    /// Gets what the parameter <paramref name="ordinal"/> of <paramref name="method"/>, one of a reference type, says about
    /// passing null for it.
    /// </summary>
    public static ValueNullability OfParameter(MetadataReader reader, MethodDefinitionHandle method, int ordinal)
    {
        var definition = reader.GetMethodDefinition(method);
        byte? annotation = null;
        if (FindParameter(reader, definition, ordinal + 1) is { } parameter)
        {
            var attributes = parameter.GetCustomAttributes();
            if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "AllowNullAttribute"))
                return ValueNullability.Nullable;
            annotation = OfOutermost(MetadataAttributes.ReadNullable(reader, attributes));
        }

        return ToNullability(annotation ?? FindContext(reader, definition));
    }

    /// <summary>
    /// Gets what <paramref name="field"/>, which is of a reference type, says about null.
    /// </summary>
    public static ValueNullability OfField(MetadataReader reader, FieldDefinition field)
        => ToNullability(OfValueRead(reader, field.GetCustomAttributes()) ?? FindContext(reader, field.GetDeclaringType()));

    /// <summary>
    /// Adds to <paramref name="type"/>, if it is an array, what it says about null for its
    /// elements, and if they are arrays, for theirs.
    /// </summary>
    /// <param name="reader">The metadata that has the type.</param>
    /// <param name="type">The type of a field or property, or of what a method returns or takes.</param>
    /// <param name="attributes">The attributes of the field, property, return value or parameter, if any.</param>
    /// <param name="context">Finds the annotation of a type that has none of its own.</param>
    public static TypeSymbol AnnotateElements(
        MetadataReader reader, TypeSymbol type, CustomAttributeHandleCollection? attributes, Func<byte?> context)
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
                annotation switch
                {
                    NotNull => ElementNullability.NotNull,
                    Nullable => ElementNullability.Nullable,
                    _ => ElementNullability.Unannotated,
                });
        }
    }

    /// <summary>
    /// Finds the annotation of what <paramref name="method"/> returns and takes that has none of its own.
    /// </summary>
    public static byte? FindContext(MetadataReader reader, MethodDefinition method)
        => MetadataAttributes.ReadNullableContext(reader, method.GetCustomAttributes()) ?? FindContext(reader, method.GetDeclaringType());

    /// <summary>
    /// Finds the annotation of the value that a field or a return value with
    /// <paramref name="attributes"/> gives, where <c>[MaybeNull]</c> and <c>[NotNull]</c> come
    /// before what its type says (rule 10.1.1).
    /// </summary>
    private static byte? OfValueRead(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "MaybeNullAttribute"))
            return Nullable;
        if (MetadataAttributes.Has(reader, attributes, CodeAnalysis, "NotNullAttribute"))
            return NotNull;

        return OfOutermost(MetadataAttributes.ReadNullable(reader, attributes));
    }

    private static ValueNullability ToNullability(byte? annotation) => annotation switch
    {
        NotNull => ValueNullability.NotNull,
        Nullable => ValueNullability.Nullable,
        _ => ValueNullability.Unannotated,
    };

    private static byte? OfOutermost(ImmutableArray<byte> annotations) => annotations is [var annotation, ..] ? annotation : null;

    /// <summary>
    /// Finds the row that has the attributes of a parameter, counted from 1, or, for 0, of the
    /// return value. A return value without attributes has none, and neither may a parameter.
    /// </summary>
    private static Parameter? FindParameter(MetadataReader reader, MethodDefinition method, int sequenceNumber)
    {
        foreach (var handle in method.GetParameters())
        {
            var parameter = reader.GetParameter(handle);
            if (parameter.SequenceNumber == sequenceNumber)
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
