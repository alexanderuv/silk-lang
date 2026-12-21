using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Silk.Testing;

/// <summary>
/// An assembly to reference in a test, with public classes, methods of the last one, and types
/// it forwards to other assemblies.
/// </summary>
/// <param name="name">The name of the assembly.</param>
internal sealed class TestAssembly(string name)
{
    /// <summary>The version of the assembly.</summary>
    public Version Version { get; init; } = new(1, 0, 0, 0);

    /// <summary>The culture of the assembly, empty for a neutral one.</summary>
    public string Culture { get; init; } = "";

    /// <summary>The public key of the assembly, empty for none.</summary>
    public ImmutableArray<byte> PublicKey { get; init; } = [];

    /// <summary>Whether the file is a module without an assembly of its own.</summary>
    public bool IsModule { get; init; }

    /// <summary>The classes the assembly declares, whose TypeDef rows start at 2.</summary>
    public ImmutableArray<(string Namespace, string Name)> Types { get; init; } = [];

    /// <summary>The public static methods of the last class, each with its signature as in metadata.</summary>
    public ImmutableArray<(string Name, ImmutableArray<byte> Signature)> Methods { get; init; } = [];

    /// <summary>The types the assembly forwards, each to the assembly named last.</summary>
    public ImmutableArray<(string Namespace, string Name, string Assembly)> Forwarders { get; init; } = [];

    /// <summary>The types the assembly exports from another module of its own.</summary>
    public ImmutableArray<(string Namespace, string Name)> ModuleTypes { get; init; } = [];

    /// <summary>
    /// Returns the PE image of the assembly.
    /// </summary>
    public byte[] Build()
    {
        var metadata = new MetadataBuilder();
        if (!IsModule)
        {
            metadata.AddAssembly(
                metadata.GetOrAddString(name), Version, metadata.GetOrAddString(Culture), metadata.GetOrAddBlob(PublicKey), flags: default, AssemblyHashAlgorithm.None);
        }

        metadata.AddModule(0, metadata.GetOrAddString($"{name}.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);

        AddType(default, "", "<Module>");
        foreach (var type in Types)
            AddType(TypeAttributes.Public, type.Namespace, type.Name);

        foreach (var method in Methods)
        {
            metadata.AddMethodDefinition(
                MethodAttributes.Public | MethodAttributes.Static, MethodImplAttributes.IL,
                metadata.GetOrAddString(method.Name), metadata.GetOrAddBlob(method.Signature), bodyOffset: -1, MetadataTokens.ParameterHandle(1));
        }

        foreach (var forwarder in Forwarders)
        {
            var target = metadata.AddAssemblyReference(
                metadata.GetOrAddString(forwarder.Assembly), Version, culture: default, publicKeyOrToken: default, flags: default, hashValue: default);
            // 0x00200000 is IsTypeForwarder, which TypeAttributes does not name.
            metadata.AddExportedType(
                (TypeAttributes)0x00200000, metadata.GetOrAddString(forwarder.Namespace), metadata.GetOrAddString(forwarder.Name), target, typeDefinitionId: 0);
        }

        foreach (var type in ModuleTypes)
        {
            var module = metadata.AddAssemblyFile(metadata.GetOrAddString("other.netmodule"), hashValue: default, containsMetadata: true);
            metadata.AddExportedType(
                TypeAttributes.Public, metadata.GetOrAddString(type.Namespace), metadata.GetOrAddString(type.Name), module, typeDefinitionId: 0);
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
