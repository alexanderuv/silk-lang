using System.Reflection.Metadata;
using Silk.Compiler.Binding;

namespace Silk.Compiler.References;

/// <summary>
/// Reads the constants of metadata: the values of C# <c>const</c> fields and the default values of parameters.
/// </summary>
internal static class MetadataConstant
{
    /// <summary>
    /// Reads the constant <paramref name="handle"/>, whatever its type is.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> if it is <c>null</c>.</returns>
    /// <exception cref="BadImageFormatException">Metadata has no constants of the constant's type.</exception>
    public static ConstantValue? Read(MetadataReader reader, ConstantHandle handle)
    {
        var constant = reader.GetConstant(handle);

        // BlobReader takes the type as an argument, so it does not report a wrong one as malformed metadata.
        if (constant.TypeCode == ConstantTypeCode.Invalid || !Enum.IsDefined(constant.TypeCode))
            throw new BadImageFormatException("A constant is of a primitive type, a string or null.");

        return reader.GetBlobReader(constant.Value).ReadConstant(constant.TypeCode) is { } value ? ConstantValue.CreateFromBoxed(value) : null;
    }
}
