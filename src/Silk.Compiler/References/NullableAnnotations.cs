using System.Reflection.Metadata;

namespace Silk.Compiler.References;

/// <summary>
/// Reads what .NET members of reference types say about null (rules 10.1 and 10.1.1). A
/// member that says nothing is not one that may be null.
/// </summary>
internal static class NullableAnnotations
{
    private const string CodeAnalysis = "System.Diagnostics.CodeAnalysis";

    // The value of an annotation for a type that may be null (runtime semantics 10.4).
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

            annotation = MetadataAttributes.ReadNullable(reader, attributes);
        }

        annotation ??= MetadataAttributes.ReadNullableContext(reader, definition.GetCustomAttributes())
            ?? FindContext(reader, definition.GetDeclaringType());
        return annotation == Nullable;
    }

    /// <summary>
    /// Gets whether <paramref name="field"/>, which is of a reference type, says that it may be null.
    /// </summary>
    public static bool MayBeNull(MetadataReader reader, FieldDefinition field)
        => (MetadataAttributes.ReadNullable(reader, field.GetCustomAttributes()) ?? FindContext(reader, field.GetDeclaringType())) == Nullable;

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
    private static byte? FindContext(MetadataReader reader, TypeDefinitionHandle type)
    {
        for (; !type.IsNil; type = reader.GetTypeDefinition(type).GetDeclaringType())
        {
            if (MetadataAttributes.ReadNullableContext(reader, reader.GetTypeDefinition(type).GetCustomAttributes()) is { } context)
                return context;
        }

        return MetadataAttributes.ReadNullableContext(reader, reader.GetCustomAttributes(EntityHandle.ModuleDefinition));
    }
}
