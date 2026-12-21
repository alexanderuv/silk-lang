using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Silk.Testing;

/// <summary>
/// An assembly to reference in a test, with public classes that have no members and types it
/// forwards to other assemblies.
/// </summary>
/// <param name="name">The name of the assembly.</param>
internal sealed class TestAssembly(string name)
{
    /// <summary>The version of the assembly.</summary>
    public Version Version { get; init; } = new(1, 0, 0, 0);

    /// <summary>The classes the assembly declares.</summary>
    public ImmutableArray<(string Namespace, string Name)> Types { get; init; } = [];

    /// <summary>The types the assembly forwards, each to the assembly named last.</summary>
    public ImmutableArray<(string Namespace, string Name, string Assembly)> Forwarders { get; init; } = [];

    /// <summary>
    /// Returns the PE image of the assembly.
    /// </summary>
    public byte[] Build()
    {
        var metadata = new MetadataBuilder();
        metadata.AddAssembly(metadata.GetOrAddString(name), Version, culture: default, publicKey: default, flags: default, AssemblyHashAlgorithm.None);
        metadata.AddModule(0, metadata.GetOrAddString($"{name}.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);

        AddType(default, "", "<Module>");
        foreach (var type in Types)
            AddType(TypeAttributes.Public, type.Namespace, type.Name);

        foreach (var forwarder in Forwarders)
        {
            var target = metadata.AddAssemblyReference(
                metadata.GetOrAddString(forwarder.Assembly), Version, culture: default, publicKeyOrToken: default, flags: default, hashValue: default);
            // 0x00200000 is IsTypeForwarder, which TypeAttributes does not name.
            metadata.AddExportedType(
                (TypeAttributes)0x00200000, metadata.GetOrAddString(forwarder.Namespace), metadata.GetOrAddString(forwarder.Name), target, typeDefinitionId: 0);
        }

        var image = new BlobBuilder();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), ilStream: new BlobBuilder()).Serialize(image);
        return image.ToArray();

        void AddType(TypeAttributes attributes, string @namespace, string typeName) => metadata.AddTypeDefinition(
            attributes,
            metadata.GetOrAddString(@namespace),
            metadata.GetOrAddString(typeName),
            baseType: default,
            MetadataTokens.FieldDefinitionHandle(1),
            MetadataTokens.MethodDefinitionHandle(1));
    }
}
