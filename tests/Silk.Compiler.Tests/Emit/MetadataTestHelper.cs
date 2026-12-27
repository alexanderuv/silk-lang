using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Reads the metadata and the instructions of the assembly that a program compiles to.
/// </summary>
internal static class MetadataTestHelper
{
    public static void Inspect(string source, Action<MetadataReader> inspect, CompilationOptions? options = null)
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(source, options: options)));
        inspect(pe.GetMetadataReader());
    }

    public static TypeDefinition FindType(MetadataReader reader, string name)
        => reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(type => reader.GetString(type.Name) == name);

    public static IReadOnlyList<string> InstructionsOf(string source, string type, string method, string parameters)
        => ILReader.Instructions(ILReader.CompileToBytes(source), type, method, parameters);

    /// <summary>
    /// Gets the names of the types of <paramref name="attributes"/>, separated by spaces, without those that say something about
    /// null, which nearly every definition has.
    /// </summary>
    public static string AttributesOf(MetadataReader reader, CustomAttributeHandleCollection attributes)
        => string.Join(' ', attributes
            .Select(handle => reader.GetMemberReference((MemberReferenceHandle)reader.GetCustomAttribute(handle).Constructor).Parent)
            .Select(type => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type).Name))
            .Where(static name => name is not ("NullableAttribute" or "NullableContextAttribute")));
}
