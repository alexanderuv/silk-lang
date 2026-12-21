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

    /// <summary>The types of other assemblies the assembly refers to, whose TypeRef rows start at 1.</summary>
    public ImmutableArray<(string Assembly, string Namespace, string Name)> TypeReferences { get; init; } = [];

    /// <summary>
    /// A compiler feature required by the method or type named first, or, if that is empty, by
    /// the assembly.
    /// </summary>
    public (string Owner, string Feature, bool IsOptional)? RequiredFeature { get; init; }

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
        var owners = new Dictionary<string, EntityHandle> { [""] = EntityHandle.AssemblyDefinition };
        foreach (var type in Types)
            owners[type.Name] = AddType(TypeAttributes.Public, type.Namespace, type.Name);

        foreach (var method in Methods)
        {
            owners[method.Name] = metadata.AddMethodDefinition(
                MethodAttributes.Public | MethodAttributes.Static, MethodImplAttributes.IL,
                metadata.GetOrAddString(method.Name), metadata.GetOrAddBlob(method.Signature), bodyOffset: -1, MetadataTokens.ParameterHandle(1));
        }

        foreach (var reference in TypeReferences)
            AddTypeReference(reference.Assembly, reference.Namespace, reference.Name);

        if (RequiredFeature is { } required)
            AddRequiredFeature(owners[required.Owner], required.Feature, required.IsOptional);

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

        TypeReferenceHandle AddTypeReference(string assembly, string @namespace, string typeName) => metadata.AddTypeReference(
            metadata.AddAssemblyReference(metadata.GetOrAddString(assembly), Version, culture: default, publicKeyOrToken: default, flags: default, hashValue: default),
            metadata.GetOrAddString(@namespace),
            metadata.GetOrAddString(typeName));

        // [CompilerFeatureRequired(feature, IsOptional = isOptional)]
        void AddRequiredFeature(EntityHandle owner, string feature, bool isOptional)
        {
            var signature = new BlobBuilder();
            new BlobEncoder(signature).MethodSignature(isInstanceMethod: true)
                .Parameters(1, static returnType => returnType.Void(), static parameters => parameters.AddParameter().Type().String());
            var attribute = AddTypeReference("System.Runtime", "System.Runtime.CompilerServices", "CompilerFeatureRequiredAttribute");
            var constructor = metadata.AddMemberReference(attribute, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));

            var value = new BlobBuilder();
            new BlobEncoder(value).CustomAttributeSignature(
                fixedArguments => fixedArguments.AddArgument().Scalar().Constant(feature),
                namedArguments =>
                {
                    var encoder = namedArguments.Count(isOptional ? 1 : 0);
                    if (isOptional)
                    {
                        encoder.AddArgument(isField: false, static type => type.ScalarType().Boolean(),
                            static name => name.Name("IsOptional"), static literal => literal.Scalar().Constant(true));
                    }
                });
            metadata.AddCustomAttribute(owner, constructor, metadata.GetOrAddBlob(value));
        }

        TypeDefinitionHandle AddType(TypeAttributes attributes, string @namespace, string typeName) => metadata.AddTypeDefinition(
            attributes,
            metadata.GetOrAddString(@namespace),
            metadata.GetOrAddString(typeName),
            baseType: default,
            MetadataTokens.FieldDefinitionHandle(1),
            MetadataTokens.MethodDefinitionHandle(1));
    }
}
